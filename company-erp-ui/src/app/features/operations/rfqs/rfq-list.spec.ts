import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { WorkingContextStore } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { chooseFromExportMenu, exporterStub, hasExportMenu, menuEntries, openExportMenu } from '../../../../testing/export';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { chooseOption, pageOf } from '../../../../testing/financial';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqList } from './rfq-list';
import { RfqNewItems } from './rfq-new-items';
import type { RfqDetail, RfqImportDetail, RfqStatus, RfqSummary } from './rfq-models';
import { RfqsApi } from './rfqs-api';

const rfq = (id: number, overrides: Partial<RfqSummary> = {}): RfqSummary => ({
  id,
  number: `RFQ-26-0000${id}`,
  status: 'draft',
  customerId: 11,
  customerCode: 'SED-C001',
  customerName: 'Acme Energy LLC',
  customerRfqNumber: `60001581${id}`,
  rfqDate: '2026-12-01',
  title: `Pumps ${id}`,
  createdByName: 'Aisha Khan',
  createdAt: '2026-12-01T09:00:00Z',
  lineCount: id + 2,
  branchId: 5,
  branchName: 'Stream Energy',
  isDeleted: false,
  version: 1,
  ...overrides,
});

const STATUSES: readonly RfqStatus[] = ['draft', 'submitted', 'returned', 'approved', 'sent'];

describe('RfqList', () => {
  const exporter = exporterStub();
  /** The rights of printing and exporting that the person has been denied. */
  const withheld = new Set<string>();
  const list = vi.fn<RfqsApi['list']>();
  const customers = vi.fn<RfqsApi['customers']>();
  const remove = vi.fn<RfqsApi['remove']>();
  const restore = vi.fn<RfqsApi['restore']>();
  const ask = vi.fn<ConfirmService['ask']>();
  const completeItems = vi.fn<RfqNewItems['complete']>();
  const companyId = signal<number | null>(1);
  const branchId = signal<number | null>(5);
  let allowed: (code: string) => boolean = () => true;
  const opened: RecordModalRequest[] = [];

  beforeEach(() => {
    exporter.download.mockClear();
    exporter.openInNewTab.mockClear();
    withheld.clear();
    opened.length = 0;
    allowed = () => true;
    companyId.set(1);
    branchId.set(5);
    list.mockReset().mockReturnValue(of(pageOf(STATUSES.map((status, index) => rfq(index + 1, { status })))));
    customers.mockReset().mockReturnValue(
      of([
        { id: 11, code: 'SED-C001', name: 'Acme Energy LLC' },
        { id: 12, code: 'SED-C002', name: 'Northwind Power' },
      ]),
    );
    remove.mockReset().mockReturnValue(of(undefined));
    restore.mockReset().mockReturnValue(of({} as RfqDetail));
    ask.mockReset().mockResolvedValue(true);
    completeItems.mockReset().mockResolvedValue({ made: 0, left: 0 });
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'rfqs', component: RfqList }]),
        exporter.provider,
        {
          provide: RfqsApi,
          // The import window asks whether the AI reader is on as soon as it opens (a double that cannot answer makes it throw after the test has ended).
          useValue: { address: () => '/api/v1/operations/rfqs', list, customers, remove, restore, activate: vi.fn(), deactivate: vi.fn(), importOptions: () => of({ aiReading: false }) },
        },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) && !withheld.has(code) } },
        { provide: ConfirmService, useValue: { ask } },
        { provide: RfqNewItems, useValue: { complete: completeItems } },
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

  async function open(url = '/rfqs') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    const element = harness.routeNativeElement as HTMLElement;
    return { harness, element };
  }

  async function loaded(url = '/rfqs') {
    const page = await open(url);
    await vi.waitFor(() => expect(textOf(page.element)).toContain('RFQ-26-00001'));
    return page;
  }

  const rowOf = (element: HTMLElement, number: string) => [...element.querySelectorAll<HTMLElement>('tbody tr')].find((candidate) => textOf(candidate).includes(number)) as HTMLElement;
  const buttonNames = (row: HTMLElement) => [...row.querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? textOf(button));
  const headerOf = (element: HTMLElement, name: string) => [...element.querySelectorAll<HTMLElement>('thead th')].find((candidate) => textOf(candidate) === name) as HTMLElement;
  const isOff = (button: HTMLButtonElement) => button.disabled || button.getAttribute('aria-disabled') === 'true';
  const menuItems = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].map((item) => textOf(item));

  /** Everything a row offers: its buttons, and what is in its menu. */
  async function offeredBy(element: HTMLElement, number: string): Promise<string[]> {
    const row = rowOf(element, number);
    const names = buttonNames(row).map((name) => name.replace(`, ${number}`, ''));
    const more = names.indexOf('More actions');
    if (more === -1) {
      return names;
    }

    buttonByName(row, `More actions, ${number}`).click();
    await vi.waitFor(() => expect(menuItems().length).toBeGreaterThan(0));
    const inMenu = menuItems().map((item) => item.replace(/\s+/g, ' ').trim());

    // The menu is closed again, and gone, before the next row's is opened.
    (document.activeElement as Element).dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    await vi.waitFor(() => expect(menuItems()).toEqual([]));
    return [...names.filter((name) => name !== 'More actions'), ...inMenu];
  }

  describe('the rows', () => {
    it('lists each RFQ with its number, customer, customer\'s number, title, lines and who made it', async () => {
      const { element } = await loaded();

      expect(headingText(element)).toBe('RFQs');
      const first = textOf(rowOf(element, 'RFQ-26-00001'));
      for (const text of ['RFQ-26-00001', 'SED-C001 — Acme Energy LLC', '600015811', 'Pumps 1', '3', 'Aisha Khan']) {
        expect(first).toContain(text);
      }
      expect([...element.querySelectorAll('thead th')].map((head) => textOf(head))).toEqual([
        'RFQ number',
        'Customer',
        "Customer's RFQ no.",
        'Title',
        'Lines',
        'Status',
        'Created by',
        'Actions',
      ]);
    });

    it('names each status in words', async () => {
      const { element } = await loaded();

      const statuses = STATUSES.map((_, index) => textOf(rowOf(element, `RFQ-26-0000${index + 1}`)));
      expect(statuses[0]).toContain('Draft');
      expect(statuses[1]).toContain('Waiting for approval');
      expect(statuses[2]).toContain('Returned');
      expect(statuses[3]).toContain('Approved');
      expect(statuses[4]).toContain('Sent to suppliers');
    });

    it('says a deleted RFQ is deleted, and sets its row apart', async () => {
      list.mockReturnValue(of(pageOf([rfq(1, { isDeleted: true, status: 'draft' })])));
      const { element } = await loaded();

      expect(textOf(rowOf(element, 'RFQ-26-00001'))).toContain('Deleted');
      expect(rowOf(element, 'RFQ-26-00001').getAttribute('data-tone')).toBe('removed');
    });

    it('links each number to the RFQ, so that it opens in the window over the list', async () => {
      const { element } = await loaded();

      const link = rowOf(element, 'RFQ-26-00002').querySelector('a') as HTMLAnchorElement;
      expect(link.getAttribute('href')).toContain('view=2');
    });
  });

  describe('the query', () => {
    it('asks for the newest number first, and for every RFQ that is not deleted', async () => {
      await loaded();

      expect(list).toHaveBeenCalledWith({ page: 1, pageSize: 25, sortBy: 'number', sortDirection: 'desc', status: 'all' });
    });

    it('can be sorted by the number, the title, the status and who made it, and not by the customer or the lines', async () => {
      const { element } = await loaded();

      for (const name of ['RFQ number', 'Title', 'Status', 'Created by']) {
        expect(headerOf(element, name).querySelector('button.sort'), name).not.toBeNull();
      }
      for (const name of ['Customer', 'Lines', "Customer's RFQ no."]) {
        expect(headerOf(element, name).querySelector('button.sort'), name).toBeNull();
      }
    });

    it('asks the server to sort by who made it with the name the server knows', async () => {
      const { element } = await loaded();

      (headerOf(element, 'Created by').querySelector('button.sort') as HTMLButtonElement).click();

      await vi.waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ sortBy: 'createdby', sortDirection: 'asc' })));
    });

    it('offers the statuses and the deleted ones, and asks for the one that is chosen', async () => {
      const { element } = await loaded();

      await chooseOption(element, 'Status', 'Waiting for approval');

      await vi.waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ status: 'submitted' })));
      await chooseOption(element, 'Status', 'Deleted');
      await vi.waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ status: 'deleted' })));
    });

    it('has every status in its choice, the first of them everything that is not deleted', async () => {
      const { element } = await loaded();
      const trigger = [...element.querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((candidate) => textOf(candidate.closest('erp-select') as HTMLElement).startsWith('Status')) as HTMLButtonElement;

      trigger.click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBeGreaterThan(0));

      expect([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option))).toEqual([
        'All (not deleted)',
        'Draft',
        'Waiting for approval',
        'Returned',
        'Approved',
        'Sent to suppliers',
        'Deleted',
      ]);
    });

    it('offers the customers as "ID — name", and asks for the one that is chosen', async () => {
      const { element } = await loaded();

      await chooseOption(element, 'Customer', 'SED-C002 — Northwind Power');

      await vi.waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ customerId: '12' })));
    });

    it('has a search box that says what it searches', async () => {
      const { element } = await loaded();

      const search = element.querySelector('input[type="search"]') as HTMLInputElement;
      expect(search.placeholder).toBe("RFQ number, customer, title or customer's RFQ number");
    });

    it('keeps the filters in the address, so that a link shows the same list', async () => {
      await loaded('/rfqs?status=returned&customerId=12&q=pump&sort=title:asc');

      expect(list).toHaveBeenLastCalledWith({ page: 1, pageSize: 25, sortBy: 'title', sortDirection: 'asc', status: 'returned', customerId: '12', search: 'pump' });
    });

    it('asks nothing and offers to choose a company when there is none', async () => {
      companyId.set(null);
      const { element } = await open();

      expect(textOf(element)).toContain('Choose a company first');
      expect(list).not.toHaveBeenCalled();
      expect(customers).not.toHaveBeenCalled();
    });
  });

  describe('what a row offers', () => {
    it('offers View, Edit and Delete on a draft and on a returned one', async () => {
      const { element } = await loaded();

      expect(await offeredBy(element, 'RFQ-26-00001')).toEqual(['View', 'Edit', 'Delete']);
      expect(await offeredBy(element, 'RFQ-26-00003')).toEqual(['View', 'Edit', 'Delete']);
    });

    it('offers View and Edit, and no Delete, on one that is waiting for approval, approved or sent: its bid can still be changed', async () => {
      const { element } = await loaded();

      for (const number of ['RFQ-26-00002', 'RFQ-26-00004', 'RFQ-26-00005']) {
        expect(await offeredBy(element, number), number).toEqual(['View', 'Edit']);
      }
    });

    it('offers only View on a locked one to a person who may not edit RFQs', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.edit;
      const { element } = await loaded();

      for (const number of ['RFQ-26-00002', 'RFQ-26-00004', 'RFQ-26-00005']) {
        expect(await offeredBy(element, number), number).toEqual(['View']);
      }
    });

    it('offers View and Restore on a deleted one, and nothing to change', async () => {
      list.mockReturnValue(of(pageOf([rfq(1, { isDeleted: true }), rfq(2, { isDeleted: true, status: 'sent' })])));
      const { element } = await loaded();

      expect(await offeredBy(element, 'RFQ-26-00001')).toEqual(['View', 'Restore']);
      expect(await offeredBy(element, 'RFQ-26-00002')).toEqual(['View', 'Restore']);
    });

    it('leaves out what the person may not do', async () => {
      allowed = (code) => code === OPERATIONS_PERMISSIONS.rfq.view;
      const { element } = await loaded();

      expect(await offeredBy(element, 'RFQ-26-00001')).toEqual(['View']);
    });

    it('offers Edit but not Delete to a person who may only change', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.delete;
      const { element } = await loaded();

      expect(await offeredBy(element, 'RFQ-26-00001')).toEqual(['View', 'Edit']);
    });

    it('does not offer Restore to a person who may not restore', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.restore;
      list.mockReturnValue(of(pageOf([rfq(1, { isDeleted: true })])));
      const { element } = await loaded();

      expect(await offeredBy(element, 'RFQ-26-00001')).toEqual(['View']);
    });

    it('offers nothing to send, export or print on a row: they are made of the whole list, or of one RFQ in its window, not of a row', async () => {
      const { element } = await loaded();

      for (const number of ['RFQ-26-00001', 'RFQ-26-00004']) {
        for (const name of await offeredBy(element, number)) {
          expect(name).not.toMatch(/send|export|print/i);
        }
      }
      expect(textOf(element.querySelector('erp-data-table') as HTMLElement)).not.toMatch(/\b(send|export|print)\b/i);
    });
  });

  describe('opening and changing one', () => {
    it('opens the window to read one, or change one, from the address', async () => {
      const { element } = await loaded();

      buttonByName(element, 'View, RFQ-26-00002').click();
      await vi.waitFor(() => expect(opened).toContainEqual({ mode: 'view', id: 2 }));

      buttonByName(element, 'Edit, RFQ-26-00001').click();
      await vi.waitFor(() => expect(opened).toContainEqual({ mode: 'edit', id: 1 }));
    });

    it('opens the window to add one, and cannot while no branch is selected', async () => {
      const { harness, element } = await loaded();

      buttonByName(element, 'Add RFQ').click();
      await vi.waitFor(() => expect(opened).toContainEqual({ mode: 'create' }));

      branchId.set(null);
      harness.detectChanges();
      expect(isOff(buttonByName(element, 'Add RFQ'))).toBe(true);
    });

    describe('importing', () => {
      const READING: RfqImportDetail = { id: 5, status: 'ready', rfqId: 77, reader: 'SAP RFQ form', needsCheck: true, isChecked: false, warnings: [], errorCode: null, errorMessage: null };

      it('has an Import button beside Add, which is raised: Add stays the one filled action, and printing and exporting come first', async () => {
        const { element } = await loaded();

        const actions = [...element.querySelectorAll('erp-page-header button')].map((button) => button.getAttribute('aria-label') ?? textOf(button));
        expect(actions).toEqual(['Print or export RFQs', 'Import', 'Add RFQ']);
      });

      it('is not offered to a person who may not add an RFQ, because it makes one', async () => {
        allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.create;
        const { element } = await loaded();

        expect(() => buttonByName(element, 'Import')).toThrow();
      });

      it('cannot be pressed while no branch is selected, as Add cannot: an RFQ is made in a branch', async () => {
        branchId.set(null);
        const { element } = await loaded();

        expect(isOff(buttonByName(element, 'Import'))).toBe(true);
      });

      it('opens the window that reads the customer\'s files', async () => {
        const { element } = await loaded();

        buttonByName(element, 'Import').click();

        await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).not.toBeNull());
        expect(textOf(document.querySelector('[role="dialog"]') as Element)).toContain("Import RFQ from the customer's files");
        TestBed.inject(ModalService).closeAll();
      });

      it('opens the RFQ that was made for checking, and loads the list again', async () => {
        vi.spyOn(TestBed.inject(ModalService), 'open').mockReturnValue({ closed: of(READING) } as never);
        const { element } = await loaded();
        const calls = list.mock.calls.length;

        buttonByName(element, 'Import').click();

        await vi.waitFor(() => expect(opened).toContainEqual({ mode: 'edit', id: 77 }));
        await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(calls));
      });

      it('has the items the files name made first, in their own window one after another, and opens the RFQ when they are done', async () => {
        vi.spyOn(TestBed.inject(ModalService), 'open').mockReturnValue({ closed: of(READING) } as never);
        let finished: (outcome: { made: number; left: number }) => void = () => undefined;
        completeItems.mockReturnValue(new Promise((resolve) => (finished = resolve)));
        const { element } = await loaded();

        buttonByName(element, 'Import').click();
        await vi.waitFor(() => expect(completeItems).toHaveBeenCalledWith(77, expect.any(Function)));
        // The items are being made: the RFQ is not opened yet.
        await Promise.resolve();
        expect(opened).toEqual([]);

        finished({ made: 2, left: 0 });
        await vi.waitFor(() => expect(opened).toContainEqual({ mode: 'edit', id: 77 }));
      });

      it('loads the list again once the items are made, so that it shows what the RFQ is now', async () => {
        vi.spyOn(TestBed.inject(ModalService), 'open').mockReturnValue({ closed: of(READING) } as never);
        let finished: (outcome: { made: number; left: number }) => void = () => undefined;
        completeItems.mockReturnValue(new Promise((resolve) => (finished = resolve)));
        const { element } = await loaded();
        buttonByName(element, 'Import').click();
        await vi.waitFor(() => expect(completeItems).toHaveBeenCalled());
        const calls = list.mock.calls.length;

        finished({ made: 1, left: 0 });

        await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(calls));
      });

      it('opens no RFQ, and no more windows, for a list that has been left meanwhile', async () => {
        vi.spyOn(TestBed.inject(ModalService), 'open').mockReturnValue({ closed: of(READING) } as never);
        let finished: (outcome: { made: number; left: number }) => void = () => undefined;
        completeItems.mockReturnValue(new Promise((resolve) => (finished = resolve)));
        const { harness, element } = await loaded();
        buttonByName(element, 'Import').click();
        await vi.waitFor(() => expect(completeItems).toHaveBeenCalled());
        const stillHere = completeItems.mock.calls[0][1] as () => boolean;
        expect(stillHere()).toBe(true);

        harness.fixture.destroy();
        expect(stillHere()).toBe(false);

        finished({ made: 1, left: 0 });
        await Promise.resolve();
        await Promise.resolve();
        expect(opened).toEqual([]);
      });

      it('opens the RFQ all the same when making its items fails in a way nobody expected', async () => {
        vi.spyOn(TestBed.inject(ModalService), 'open').mockReturnValue({ closed: of(READING) } as never);
        completeItems.mockRejectedValue(new Error('something nobody expected'));
        const { element } = await loaded();

        buttonByName(element, 'Import').click();

        await vi.waitFor(() => expect(opened).toContainEqual({ mode: 'edit', id: 77 }));
      });

      it('makes no items for a reading that made no RFQ', async () => {
        vi.spyOn(TestBed.inject(ModalService), 'open').mockReturnValue({ closed: of({ ...READING, rfqId: null }) } as never);
        const { element } = await loaded();

        buttonByName(element, 'Import').click();
        await Promise.resolve();
        await Promise.resolve();

        expect(completeItems).not.toHaveBeenCalled();
        expect(opened).toEqual([]);
      });

      it('makes no items when the window was closed without a reading', async () => {
        vi.spyOn(TestBed.inject(ModalService), 'open').mockReturnValue({ closed: of(undefined) } as never);
        const { element } = await loaded();

        buttonByName(element, 'Import').click();
        await Promise.resolve();
        await Promise.resolve();

        expect(completeItems).not.toHaveBeenCalled();
      });

      it('opens the RFQ of a reading that nobody could read as well: it has the files, and no lines', async () => {
        vi.spyOn(TestBed.inject(ModalService), 'open').mockReturnValue({ closed: of({ ...READING, status: 'unreadable', needsCheck: false }) } as never);
        const { element } = await loaded();

        buttonByName(element, 'Import').click();

        await vi.waitFor(() => expect(opened).toContainEqual({ mode: 'edit', id: 77 }));
      });

      it('opens nothing when the window was closed without a reading', async () => {
        vi.spyOn(TestBed.inject(ModalService), 'open').mockReturnValue({ closed: of(undefined) } as never);
        const { element } = await loaded();
        const calls = list.mock.calls.length;

        buttonByName(element, 'Import').click();
        await Promise.resolve();
        await Promise.resolve();

        expect(opened).toEqual([]);
        expect(list.mock.calls.length).toBe(calls);
      });
    });

    it('does not offer Add RFQ to a person who may not add one', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.create;
      const { element } = await loaded();

      expect(() => buttonByName(element, 'Add RFQ')).toThrow();
    });

    it('asks before it deletes one, and says so when it is done', async () => {
      const { element } = await loaded();

      buttonByName(element, 'More actions, RFQ-26-00001').click();
      await vi.waitFor(() => expect(menuItems()).toContain('Delete'));
      (document.querySelector('.cdk-overlay-container [role="menuitem"]:last-child') as HTMLElement).click();

      await vi.waitFor(() => expect(remove).toHaveBeenCalledWith(1));
      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Delete RFQ?', confirmLabel: 'Delete' }));
      expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('RFQ-26-00001 deleted.');
    });

    it('deletes nothing when the question is answered no', async () => {
      ask.mockResolvedValue(false);
      const { element } = await loaded();

      buttonByName(element, 'More actions, RFQ-26-00001').click();
      await vi.waitFor(() => expect(menuItems()).toContain('Delete'));
      (document.querySelector('.cdk-overlay-container [role="menuitem"]:last-child') as HTMLElement).click();

      await vi.waitFor(() => expect(ask).toHaveBeenCalled());
      expect(remove).not.toHaveBeenCalled();
    });

    it('says what the server says when it will not delete one, because it is no longer a draft', async () => {
      remove.mockReturnValue(
        throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'rfq.not_changeable', detail: 'This RFQ is waiting for approval, so it cannot be changed.' } })),
      );
      const { element } = await loaded();

      buttonByName(element, 'More actions, RFQ-26-00001').click();
      await vi.waitFor(() => expect(menuItems()).toContain('Delete'));
      (document.querySelector('.cdk-overlay-container [role="menuitem"]:last-child') as HTMLElement).click();

      await vi.waitFor(() =>
        expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('This RFQ is waiting for approval, so it cannot be changed.'),
      );
    });

    it('brings a deleted one back, and loads the list again', async () => {
      list.mockReturnValue(of(pageOf([rfq(1, { isDeleted: true })])));
      const { element } = await loaded();
      const calls = list.mock.calls.length;

      buttonByName(element, 'Restore, RFQ-26-00001').click();

      await vi.waitFor(() => expect(restore).toHaveBeenCalledWith(1));
      await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(calls));
      expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('RFQ-26-00001 restored.');
    });
  });

  it('says there are none, and how to add the first, to a person who may', async () => {
    list.mockReturnValue(of(pageOf([])));
    const { element } = await open();

    await vi.waitFor(() => expect(textOf(element)).toContain('No RFQs yet'));
    expect(textOf(element)).toContain('Add the first RFQ.');
  });

  it('has no accessibility violations', async () => {
    const { element } = await loaded();

    await expectNoAxeViolations(element);
  });

  describe('printing and exporting', () => {
    const MENU = 'Print or export RFQs';
    const PRINT = 'operations.activity.rfqs.rfq.print';
    const EXPORT = 'operations.activity.rfqs.rfq.export';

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
      const { element } = await show('/rfqs?status=returned&customerId=12&q=pump&sort=title:asc&page=2');

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/operations/rfqs/print', 'RFQs.pdf', { sortBy: 'title', sortDirection: 'asc', status: 'returned', customerId: '12', search: 'pump' });
      expect(exporter.download).not.toHaveBeenCalled();
    });

    it('downloads what the list shows as a PDF or as an Excel file, under the address of the list', async () => {
      const { element } = await show('/rfqs?status=returned&customerId=12&q=pump&sort=title:asc&page=2');

      await chooseFromExportMenu(element, MENU, 'Download PDF');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(1));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/operations/rfqs/export', 'RFQs.pdf', { ...{ sortBy: 'title', sortDirection: 'asc', status: 'returned', customerId: '12', search: 'pump' }, format: 'pdf' });

      await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menu"]')).toBeNull());
      await chooseFromExportMenu(element, MENU, 'Download Excel');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(2));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/operations/rfqs/export', 'RFQs.xlsx', { ...{ sortBy: 'title', sortDirection: 'asc', status: 'returned', customerId: '12', search: 'pump' }, format: 'xlsx' });
    });

    it('asks for what the list shows when the person chooses, and not for what it showed when the page was drawn', async () => {
      const { harness, element } = await show('/rfqs?status=returned&customerId=12&q=pump&sort=title:asc&page=2');
      await harness.navigateByUrl('/rfqs?status=draft&q=valve&sort=number:desc');
      harness.detectChanges();
      await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(1));

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/operations/rfqs/print', 'RFQs.pdf', { sortBy: 'number', sortDirection: 'desc', status: 'draft', search: 'valve' });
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
