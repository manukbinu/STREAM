import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ITEM_CREATOR, type MadeItem, type NewItemRequest } from '@erp/core';
import { ConfirmService, NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { EMPTY_BID } from './rfq-bid-models';
import { MAKE_ITEMS_PERMISSION } from './rfq-line-dialog';
import type { RfqDetail, RfqLineDetail } from './rfq-models';
import { RfqNewItems } from './rfq-new-items';
import { RfqsApi } from './rfqs-api';

const line = (id: number, overrides: Partial<RfqLineDetail> = {}): RfqLineDetail => ({
  id,
  lineNumber: id,
  customerLineReference: String(id * 10),
  itemId: null,
  itemCode: null,
  itemName: null,
  customerMaterialNumber: `1200${id}`,
  description: `Item ${id} short text`,
  quantity: 1,
  unitId: 2,
  unitCode: 'EA',
  unitName: 'Each',
  requiredDate: '2026-12-15',
  specification: `Specification ${id}`,
  manufacturerName: 'COMEM S.p.A.: ITALY',
  partNumber: `PN-${id}`,
  details: [],
  certificates: [],
  suppliers: null,
  manufacturerId: 6,
  ...overrides,
});

const rfqOf = (lines: readonly RfqLineDetail[], overrides: Partial<RfqDetail> = {}): RfqDetail => ({
  id: 77,
  number: 'RFQ-26-00001',
  status: 'draft',
  isChangeable: true,
  customerId: 11,
  customerCode: 'SED-C001',
  customerName: 'Acme Energy LLC',
  customerRfqNumber: '6000158172',
  rfqDate: '2026-11-27',
  title: 'Transformers',
  buyerName: 'A. Buyer',
  buyerEmail: 'buyer@example.test',
  currency: 'USD',
  incoterm: 'DDU',
  incotermPlace: 'Micco Store',
  shipTo: null,
  remarks: null,
  createdByName: 'Aisha Khan',
  approverRoleName: null,
  returnReason: null,
  statusChangedAt: null,
  statusChangedByName: null,
  canApprove: false,
  submitProblems: [],
  lines,
  files: [],
  import: null,
  bid: EMPTY_BID,
  branchId: 5,
  branchName: 'Stream Energy',
  isDeleted: false,
  createdAt: '2026-12-13T09:00:00Z',
  modifiedAt: null,
  version: 3,
  ...overrides,
});

describe('RfqNewItems', () => {
  const get = vi.fn<RfqsApi['get']>();
  const update = vi.fn<RfqsApi['update']>();
  const create = vi.fn<(request: NewItemRequest) => Promise<MadeItem | undefined>>();
  const ask = vi.fn<ConfirmService['ask']>();
  const success = vi.fn();
  const error = vi.fn();
  let allowed: (code: string) => boolean = () => true;
  let made = 0;

  /** A window that saves the item it was started for, and gives it the next ID. */
  const saves = async (request: NewItemRequest): Promise<MadeItem> => {
    made += 1;
    return { id: 100 + made, code: `ITM-0000${made}`, name: request.name };
  };

  const items = () => TestBed.inject(RfqNewItems);

  beforeEach(() => {
    made = 0;
    allowed = () => true;
    get.mockReset();
    update.mockReset().mockImplementation((id) => of(rfqOf([], { id })));
    create.mockReset().mockImplementation(saves);
    ask.mockReset().mockResolvedValue(true);
    success.mockReset();
    error.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: RfqsApi, useValue: { get, update } },
        { provide: ITEM_CREATOR, useValue: { create } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask } },
        { provide: NotificationService, useValue: { success, error } },
      ],
    });
  });

  describe('whether it can be asked at all', () => {
    it('can, for a person who may make items, where the application has a window to make them in', () => {
      expect(items().canMake()).toBe(true);
    });

    it('cannot for a person who may not make items', () => {
      allowed = (code) => code !== MAKE_ITEMS_PERMISSION;

      expect(items().canMake()).toBe(false);
    });

    it('cannot where the application has no window to add an item in', () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({
        providers: [
          { provide: RfqsApi, useValue: { get, update } },
          { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
          { provide: ConfirmService, useValue: { ask } },
          { provide: NotificationService, useValue: { success, error } },
        ],
      });

      expect(items().canMake()).toBe(false);
    });
  });

  describe('when there is nothing to ask', () => {
    it('does nothing where the application has no window to add an item in, and does not even read the RFQ', async () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({
        providers: [
          { provide: RfqsApi, useValue: { get, update } },
          { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
          { provide: ConfirmService, useValue: { ask } },
          { provide: NotificationService, useValue: { success, error } },
        ],
      });

      expect(await items().complete(77)).toEqual({ made: 0, left: 0 });
      expect(get).not.toHaveBeenCalled();
    });

    it('does nothing for a person who may not make items, and does not even read the RFQ', async () => {
      allowed = (code) => code !== MAKE_ITEMS_PERMISSION;

      expect(await items().complete(77)).toEqual({ made: 0, left: 0 });
      expect(get).not.toHaveBeenCalled();
      expect(create).not.toHaveBeenCalled();
    });

    it('does nothing for an RFQ whose lines all have their items', async () => {
      get.mockReturnValue(of(rfqOf([line(1, { itemId: 5, itemCode: 'SED-I005', itemName: 'Bolt' })])));

      expect(await items().complete(77)).toEqual({ made: 0, left: 0 });
      expect(create).not.toHaveBeenCalled();
      expect(update).not.toHaveBeenCalled();
      expect(success).not.toHaveBeenCalled();
    });

    it('does nothing for an RFQ that cannot be changed any more', async () => {
      get.mockReturnValue(of(rfqOf([line(1)], { status: 'submitted', isChangeable: false })));

      expect(await items().complete(77)).toEqual({ made: 0, left: 0 });
      expect(create).not.toHaveBeenCalled();
    });

    it('leaves an RFQ it cannot read to its own window, which says why', async () => {
      get.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));

      expect(await items().complete(77)).toEqual({ made: 0, left: 0 });
      expect(create).not.toHaveBeenCalled();
      expect(error).not.toHaveBeenCalled();
    });
  });

  describe('making the items', () => {
    const twoLines = () => rfqOf([line(1, { lineNumber: 1 }), line(2, { lineNumber: 2, customerMaterialNumber: '12002', manufacturerId: null })]);

    it('opens one window for each line that has no item, one after another, each started with what the file said', async () => {
      get.mockReturnValue(of(twoLines()));
      const order: string[] = [];
      create.mockImplementation(async (request) => {
        order.push(request.title);
        return saves(request);
      });

      await items().complete(77);

      expect(order).toEqual(['Add item 1 of 2', 'Add item 2 of 2']);
      expect(create).toHaveBeenNthCalledWith(1, {
        title: 'Add item 1 of 2',
        description: "For line 1 of the customer's RFQ 6000158172. Fill in what is missing, then save.",
        name: 'Item 1 short text',
        specification: 'Specification 1',
        unitId: 2,
        manufacturerId: 6,
        manufacturerName: 'COMEM S.p.A.: ITALY',
        manufacturerPartNumber: 'PN-1',
        customerNumber: { customerId: 11, customerCode: 'SED-C001', customerName: 'Acme Energy LLC', materialNumber: '12001' },
      });
      // The manufacturer of the second line is not one of the company's: the window is told, and starts without one.
      expect(create.mock.calls[1][0]).toMatchObject({ manufacturerId: null, manufacturerName: 'COMEM S.p.A.: ITALY' });
    });

    it('opens the next window only when the one before has been saved', async () => {
      get.mockReturnValue(of(twoLines()));
      let save: (item: MadeItem) => void = () => undefined;
      create.mockReset().mockImplementationOnce(() => new Promise<MadeItem>((resolve) => (save = resolve))).mockImplementation(saves);

      const done = items().complete(77);
      await vi.waitFor(() => expect(create).toHaveBeenCalledTimes(1));
      await Promise.resolve();
      expect(create).toHaveBeenCalledTimes(1);

      save({ id: 101, code: 'ITM-00001', name: 'Item 1 short text' });
      await done;
      expect(create).toHaveBeenCalledTimes(2);
    });

    it('then saves the RFQ once, as it is, with every item named on its line, and says so', async () => {
      const rfq = twoLines();
      get.mockReturnValueOnce(of(rfq)).mockReturnValueOnce(of({ ...rfq, version: 9 }));

      const outcome = await items().complete(77);

      expect(outcome).toEqual({ made: 2, left: 0 });
      expect(update).toHaveBeenCalledTimes(1);
      const [id, input] = update.mock.calls[0];
      expect(id).toBe(77);
      // What is sent is the RFQ as it was read just before: its version, its header, its lines in their order and with their ids; the files are left to the server.
      expect(input).toMatchObject({ customerId: 11, customerRfqNumber: '6000158172', title: 'Transformers', currency: 'USD', version: 9 });
      expect(input).not.toHaveProperty('fileIds');
      expect(input.lines?.map((each) => ({ id: each.id, itemId: each.itemId, newItem: each.newItem }))).toEqual([
        { id: 1, itemId: 101, newItem: undefined },
        { id: 2, itemId: 102, newItem: undefined },
      ]);
      expect(success).toHaveBeenCalledWith('2 items added and named on the lines.');
    });

    it('says "item" when there was one', async () => {
      get.mockReturnValue(of(rfqOf([line(1)])));

      await items().complete(77);

      expect(success).toHaveBeenCalledWith('1 item added and named on the lines.');
      expect(create.mock.calls[0][0].title).toBe('Add item');
    });

    it('leaves the lines that have their items as they are', async () => {
      get.mockReturnValue(of(rfqOf([line(1, { itemId: 5, itemCode: 'SED-I005', itemName: 'Bolt' }), line(2)])));

      await items().complete(77);

      expect(create).toHaveBeenCalledTimes(1);
      expect(create.mock.calls[0][0].description).toContain('line 2');
      expect(update.mock.calls[0][1].lines?.map((each) => each.itemId)).toEqual([5, 101]);
    });

    it('asks once for the lines that give the customer\'s same number for the item, and names the item on each of them', async () => {
      get.mockReturnValue(of(rfqOf([line(1, { customerMaterialNumber: '12001' }), line(2, { customerMaterialNumber: '12002' }), line(3, { customerMaterialNumber: ' 12001 ' })])));

      const outcome = await items().complete(77);

      expect(create).toHaveBeenCalledTimes(2);
      expect(create.mock.calls[0][0].description).toContain('lines 1 and 3');
      expect(update.mock.calls[0][1].lines?.map((each) => each.itemId)).toEqual([101, 102, 101]);
      expect(outcome).toEqual({ made: 2, left: 0 });
      expect(success).toHaveBeenCalledWith('2 items added and named on the lines.');
    });
  });

  describe('closing a window without saving', () => {
    const threeLines = () => rfqOf([line(1), line(2), line(3)]);

    it('leaves that line without an item and asks whether to show the next, naming how many are waiting', async () => {
      get.mockReturnValue(of(threeLines()));
      create.mockReset().mockResolvedValueOnce(undefined).mockImplementation(saves);

      const outcome = await items().complete(77);

      expect(ask).toHaveBeenCalledTimes(1);
      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Leave this item for later?', message: expect.stringContaining('2 more items are waiting'), emphasis: 'cancel' }));
      // Going on makes the other two, and the first stays as it was.
      expect(create).toHaveBeenCalledTimes(3);
      expect(update.mock.calls[0][1].lines?.map((each) => each.itemId)).toEqual([undefined, 101, 102]);
      expect(outcome).toEqual({ made: 2, left: 1 });
    });

    it('says "item is" when one is waiting', async () => {
      get.mockReturnValue(of(rfqOf([line(1), line(2)])));
      create.mockReset().mockResolvedValueOnce(undefined).mockImplementation(saves);

      await items().complete(77);

      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ message: expect.stringContaining('1 more item is waiting') }));
    });

    it('stops there when the person says so, and saves the items that were made before', async () => {
      get.mockReturnValue(of(threeLines()));
      create.mockReset().mockImplementationOnce(saves).mockResolvedValueOnce(undefined);
      ask.mockResolvedValue(false);

      const outcome = await items().complete(77);

      expect(create).toHaveBeenCalledTimes(2);
      expect(update.mock.calls[0][1].lines?.map((each) => each.itemId)).toEqual([101, undefined, undefined]);
      expect(outcome).toEqual({ made: 1, left: 2 });
    });

    it('saves nothing when no item was made, and says nothing of items', async () => {
      get.mockReturnValue(of(threeLines()));
      create.mockReset().mockResolvedValue(undefined);
      ask.mockResolvedValue(false);

      const outcome = await items().complete(77);

      expect(create).toHaveBeenCalledTimes(1);
      expect(update).not.toHaveBeenCalled();
      expect(success).not.toHaveBeenCalled();
      expect(outcome).toEqual({ made: 0, left: 3 });
    });

    it('asks nothing when the window that was closed was the last', async () => {
      get.mockReturnValue(of(rfqOf([line(1), line(2)])));
      create.mockReset().mockImplementationOnce(saves).mockResolvedValueOnce(undefined);

      const outcome = await items().complete(77);

      expect(ask).not.toHaveBeenCalled();
      expect(outcome).toEqual({ made: 1, left: 1 });
    });
  });

  describe('when something goes wrong', () => {
    it('opens no window for a screen that has gone', async () => {
      get.mockReturnValue(of(rfqOf([line(1), line(2)])));
      let here = true;
      create.mockReset().mockImplementation(async (request) => {
        here = false;
        return saves(request);
      });

      await items().complete(77, () => here);

      // The first window was open when the screen went: the item it made is still named, and no second window is opened.
      expect(create).toHaveBeenCalledTimes(1);
      expect(update.mock.calls[0][1].lines?.map((each) => each.itemId)).toEqual([101, undefined]);
    });

    it('does not ask whether to go on for a screen that has gone', async () => {
      get.mockReturnValue(of(rfqOf([line(1), line(2)])));
      let here = true;
      create.mockReset().mockImplementation(async () => {
        here = false;
        return undefined;
      });

      await items().complete(77, () => here);

      expect(ask).not.toHaveBeenCalled();
      expect(create).toHaveBeenCalledTimes(1);
    });

    it('says when the window could not be opened, and still names the items that were made before it', async () => {
      get.mockReturnValue(of(rfqOf([line(1), line(2)])));
      create.mockReset().mockImplementationOnce(saves).mockRejectedValueOnce(new Error('chunk failed'));

      const outcome = await items().complete(77);

      expect(error).toHaveBeenCalledWith('The window to add an item could not be opened. Try again, or add the items from Items.');
      expect(update.mock.calls[0][1].lines?.map((each) => each.itemId)).toEqual([101, undefined]);
      expect(outcome).toEqual({ made: 1, left: 1 });
    });

    it('says what the server said when the RFQ cannot be saved with the items, and does not claim they were named', async () => {
      get.mockReturnValue(of(rfqOf([line(1)])));
      update.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 409, error: { title: 'Conflict', status: 409, detail: 'The RFQ was changed by someone else.', code: 'record.stale' } })));

      const outcome = await items().complete(77);

      expect(error).toHaveBeenCalledTimes(1);
      expect(error.mock.calls[0][0]).toContain('The items were added, but they could not be named on the RFQ\'s lines');
      expect(error.mock.calls[0][0]).toContain('Choose them on the lines.');
      expect(success).not.toHaveBeenCalled();
      expect(outcome).toEqual({ made: 1, left: 1 });
    });

    it('ends what the server said with a full stop when it did not, so that the next sentence starts as one', async () => {
      get.mockReturnValue(of(rfqOf([line(1)])));
      update.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 403, error: { title: 'Forbidden', status: 403, detail: 'You may not change RFQs', code: 'auth.permission_denied' } })));

      await items().complete(77);

      expect(error.mock.calls[0][0]).toMatch(/lines: You may not change RFQs\. Choose them on the lines\.$/);
    });

    it('says so when the RFQ cannot be read again to be saved', async () => {
      const rfq = rfqOf([line(1)]);
      get.mockReturnValueOnce(of(rfq)).mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 500 })));

      await items().complete(77);

      expect(update).not.toHaveBeenCalled();
      expect(error.mock.calls[0][0]).toContain('could not be named');
    });
  });
});
