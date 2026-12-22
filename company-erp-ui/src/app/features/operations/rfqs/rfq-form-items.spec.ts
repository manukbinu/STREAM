import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FileDownloads } from '@erp/core';
import { ConfirmService, ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { bidApi, rfqDetail, rfqLineDetail, submittedRfq } from '../../../../testing/rfq';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqForm } from './rfq-form';
import type { RfqDetail } from './rfq-models';
import { RfqNewItems, type NewItemsOutcome } from './rfq-new-items';
import { RfqsApi } from './rfqs-api';

const refusal = (status: number, error: unknown) => throwError(() => new HttpErrorResponse({ status, error }));

const NAME = 'Add the missing items';

/** A line that has no item yet, as the server says it. */
const lacking = (id: number) => rfqLineDetail(id, { itemId: null, itemCode: null, itemName: null, suppliers: null });

/** The same line once its item has been made and named on it. */
const named = (id: number) => rfqLineDetail(id, { itemId: 9, itemCode: 'ITM-00009', itemName: 'Gasket 80 mm', suppliers: { basis: 'manufacturer', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC' }] } });

/** A draft whose second line has no item. */
const draft = (overrides: Partial<RfqDetail> = {}): RfqDetail => rfqDetail({ lines: [rfqLineDetail(1), lacking(2)], ...overrides });

/** The same RFQ once the item of its second line has been made and named on it, as the server says it then. */
const completed = (overrides: Partial<RfqDetail> = {}): RfqDetail => draft({ lines: [rfqLineDetail(1), named(2)], version: 42, ...overrides });

describe('RfqForm: adding the missing items', () => {
  const update = vi.fn();
  const get = vi.fn();
  const complete = vi.fn<RfqNewItems['complete']>();
  let allowed: (code: string) => boolean = () => true;
  let canMake = true;

  beforeEach(() => {
    allowed = () => true;
    canMake = true;
    update.mockReset();
    get.mockReset();
    complete.mockReset().mockResolvedValue({ made: 1, left: 0 });
    TestBed.configureTestingModule({
      providers: [
        {
          provide: RfqsApi,
          useValue: {
            address: () => '/api/v1/operations/rfqs',
            create: vi.fn(),
            update,
            get,
            upload: vi.fn(),
            customers: () => of([{ id: 11, code: 'SED-C001', name: 'Acme Energy LLC' }]),
            rfqTypes: () => of([{ id: 5, code: 'RFQ', name: 'Request for Quotation' }]),
            findItems: () => of([]),
            suppliersOfItem: () => of({ basis: null, suppliers: [] }),
            fileUrl: (rfqId: number, fileId: number) => `/api/v1/operations/rfqs/${rfqId}/files/${fileId}`,
            units: () => of([]),
            productGroups: () => of([]),
            certificates: () => of([]),
            nextItemCode: () => of(null),
            ...bidApi(),
          },
        },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: FileDownloads, useValue: { save: vi.fn() } },
        { provide: ConfirmService, useValue: { ask: vi.fn(), askReason: vi.fn() } },
        // The windows themselves are RfqNewItems' own (rfq-new-items.spec.ts): here only what the RFQ's window asks of it, and does with the answer.
        { provide: RfqNewItems, useValue: { canMake: () => canMake, complete } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  /** The window on top: the small one over the RFQ's, while one is open. */
  const topDialog = () => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')].at(-1) as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const hasText = (text: string) => textOf(dialog()).includes(text);
  const alerts = () => [...dialog().querySelectorAll('[role="alert"] .message')].map((message) => textOf(message));
  const tab = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((each) => textOf(each).startsWith(name)) as HTMLButtonElement;
  const selectedTab = () => textOf(dialog().querySelector('[role="tab"][aria-selected="true"]') as Element);
  const isOff = (button: HTMLButtonElement) => button.disabled || button.getAttribute('aria-disabled') === 'true';
  const press = () => buttonByName(dialog(), NAME).click();
  /** Lets what is waiting to happen happen: for a thing that must not. */
  const settle = () => new Promise<void>((resolve) => setTimeout(resolve, 0));

  /** Closes what is open and waits until it has gone, so that what is opened next is not mistaken for it. */
  async function closeAll(): Promise<void> {
    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
  }

  async function open(mode: 'create' | 'edit' | 'view', record: RfqDetail | null = null) {
    const ref = TestBed.inject(ModalService).open<RfqForm, RfqDetail, RecordModalData<RfqDetail>>(RfqForm, {
      title: 'RFQ',
      mode,
      size: 'fullscreen',
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form, .reading')).not.toBeNull());
    const saved = vi.fn();
    ref.saved.subscribe(saved);
    return { ref, saved };
  }

  describe('where it is offered', () => {
    it('is on the Items tab of a saved draft, to a person who may change it and make items, while some line has no item', async () => {
      await open('edit', draft());

      expect(buttonByName(dialog(), NAME)).toBeTruthy();
    });

    it('is not offered once every line has its item', async () => {
      await open('edit', rfqDetail());

      expect(() => buttonByName(dialog(), NAME)).toThrow();
    });

    it('is not offered while the RFQ is only being looked at', async () => {
      await open('view', draft());

      expect(() => buttonByName(dialog(), NAME)).toThrow();
    });

    it('is not offered for an RFQ that cannot be changed any more', async () => {
      await open('edit', submittedRfq({ lines: [rfqLineDetail(1), lacking(2)] }));

      expect(() => buttonByName(dialog(), NAME)).toThrow();
    });

    it('is not offered to a person who may not make items, nor where the application cannot open the window: the older way is left as it was', async () => {
      canMake = false;
      await open('edit', draft());

      expect(() => buttonByName(dialog(), NAME)).toThrow();
      expect(buttonByName(dialog(), 'Make new items for the lines without one')).toBeTruthy();
    });

    it('is not offered to a person who may not change RFQs', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.edit;
      await open('edit', draft());

      expect(() => buttonByName(dialog(), NAME)).toThrow();
    });

    it('is not offered in a window that makes a new RFQ: there is nothing saved to name the items on', async () => {
      await open('create');
      tab('Items').click();
      await vi.waitFor(() => expect(buttonByName(dialog(), 'Add line')).toBeTruthy());
      buttonByName(dialog(), 'Add line').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(2));
      typeInto(fieldByLabel(topDialog(), 'Description'), 'Gasket 80 mm');
      typeInto(fieldByLabel(topDialog(), 'Quantity'), '4');
      buttonByName(topDialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(tab('Items'))).toBe('Items 1'));

      expect(buttonByName(dialog(), 'Make new items for the lines without one')).toBeTruthy();
      expect(() => buttonByName(dialog(), NAME)).toThrow();
    });
  });

  describe('pressing it', () => {
    it('makes the items of an RFQ that has nothing unsaved at once, and shows the RFQ as the server says it is afterwards', async () => {
      get.mockReturnValue(of(completed()));
      const { saved } = await open('edit', draft());

      press();

      await vi.waitFor(() => expect(complete).toHaveBeenCalledWith(7, expect.any(Function)));
      await vi.waitFor(() => expect(hasText('ITM-00009 — Gasket 80 mm')).toBe(true));
      expect(update).not.toHaveBeenCalled();
      expect(get).toHaveBeenCalledWith(7);
      // The lines have their items now, so there is nothing left to ask for.
      expect(() => buttonByName(dialog(), NAME)).toThrow();
      // The list that opened the window loads again, while the window stays open.
      expect(saved).toHaveBeenCalledWith(expect.objectContaining({ version: 42 }));
    });

    it('saves what was changed and not saved first, and makes the items for the RFQ as that save answered', async () => {
      update.mockReturnValue(of(draft({ title: 'Pumps and valves', version: 42 })));
      get.mockReturnValue(of(completed({ title: 'Pumps and valves', version: 43 })));
      const { saved } = await open('edit', draft());
      typeInto(field('Title'), 'Pumps and valves');

      press();

      await vi.waitFor(() => expect(complete).toHaveBeenCalledWith(7, expect.any(Function)));
      expect(update).toHaveBeenCalledOnce();
      expect(update.mock.calls[0][0]).toBe(7);
      expect(update.mock.calls[0][1]).toMatchObject({ title: 'Pumps and valves', version: 41 });
      expect(update.mock.invocationCallOrder[0]).toBeLessThan(complete.mock.invocationCallOrder[0]);
      // The list is told of the save, and of the items.
      await vi.waitFor(() => expect(saved).toHaveBeenCalledWith(expect.objectContaining({ version: 43 })));
      expect(saved).toHaveBeenCalledWith(expect.objectContaining({ version: 42 }));
      await vi.waitFor(() => expect(field('Title').value).toBe('Pumps and valves'));
    });

    it('makes nothing while something typed is wrong, and takes the person to it', async () => {
      await open('edit', draft());
      tab('Items').click();
      await vi.waitFor(() => expect(selectedTab()).toContain('Items'));
      typeInto(field('Buyer email'), 'not an address');

      press();

      await vi.waitFor(() => expect(selectedTab()).toContain('Details'));
      expect(hasText('Enter a valid email address.')).toBe(true);
      expect(update).not.toHaveBeenCalled();
      expect(complete).not.toHaveBeenCalled();
    });

    it('stops when the save is refused, and says why as Save does', async () => {
      update.mockReturnValue(refusal(400, { code: 'validation_failed', errors: { 'lines[1].quantity': ['The quantity must be greater than zero.'] } }));
      const { ref } = await open('edit', draft());
      typeInto(field('Title'), 'Valves');

      press();

      await vi.waitFor(() => expect(alerts()).toContain('Line 2: The quantity must be greater than zero.'));
      expect(complete).not.toHaveBeenCalled();
      expect(get).not.toHaveBeenCalled();
      // Nothing is being done any more: the window can be closed, and the button pressed again.
      expect(ref.busy()).toBe(false);
      await vi.waitFor(() => expect(buttonByName(dialog(), NAME).getAttribute('aria-busy')).toBeNull());
    });

    it('leaves the RFQ as it is when every window was closed without saving', async () => {
      complete.mockResolvedValue({ made: 0, left: 1 });
      const { ref, saved } = await open('edit', draft());

      press();

      await vi.waitFor(() => expect(complete).toHaveBeenCalled());
      await vi.waitFor(() => expect(ref.busy()).toBe(false));
      expect(get).not.toHaveBeenCalled();
      expect(saved).not.toHaveBeenCalled();
      // The line still has no item, so the button is still there for another try.
      await vi.waitFor(() => expect(buttonByName(dialog(), NAME).getAttribute('aria-busy')).toBeNull());
    });

    it('reads the RFQ again when nothing could be done, which shows where it stands now', async () => {
      complete.mockResolvedValue({ made: 0, left: 0 });
      get.mockReturnValue(of(submittedRfq({ lines: [rfqLineDetail(1), lacking(2)] })));
      await open('edit', draft());

      press();

      await vi.waitFor(() => expect(hasText('This RFQ is waiting for approval, so it cannot be changed.')).toBe(true));
      expect(() => buttonByName(dialog(), NAME)).toThrow();
    });

    it('says so when the RFQ cannot be read again after the items were made', async () => {
      get.mockReturnValue(refusal(500, { code: 'server.error', detail: 'The server could not read the RFQ.' }));
      await open('edit', draft());

      press();

      await vi.waitFor(() => expect(alerts()).toEqual(['The RFQ could not be read again: The server could not read the RFQ. Close it and open it again to see its lines.']));
    });

    it('still reads the RFQ again when asking for the windows failed unexpectedly, so that what was made is shown', async () => {
      complete.mockRejectedValue(new Error('boom'));
      get.mockReturnValue(of(completed()));
      await open('edit', draft());

      press();

      await vi.waitFor(() => expect(hasText('ITM-00009 — Gasket 80 mm')).toBe(true));
    });

    it('keeps the focus in the window when the button that had it is gone, because every line has its item now', async () => {
      get.mockReturnValue(of(completed()));
      await open('edit', draft());
      tab('Items').click();
      await vi.waitFor(() => expect(selectedTab()).toContain('Items'));
      buttonByName(dialog(), NAME).focus();
      expect(document.activeElement).toBe(buttonByName(dialog(), NAME));

      press();

      await vi.waitFor(() => expect(() => buttonByName(dialog(), NAME)).toThrow());
      await vi.waitFor(() => expect(document.activeElement).toBe(tab('Items')));
    });

    it('leaves the focus where it is when the button is still there', async () => {
      complete.mockResolvedValue({ made: 0, left: 1 });
      const { ref } = await open('edit', draft());
      tab('Items').click();
      await vi.waitFor(() => expect(selectedTab()).toContain('Items'));
      buttonByName(dialog(), NAME).focus();

      press();
      await vi.waitFor(() => expect(complete).toHaveBeenCalled());
      await vi.waitFor(() => expect(ref.busy()).toBe(false));
      await settle();

      expect(document.activeElement).toBe(buttonByName(dialog(), NAME));
    });

    it('is busy while the windows are open: the RFQ cannot be closed from under them, and nothing else is done meanwhile', async () => {
      let finish: (outcome: NewItemsOutcome) => void = () => undefined;
      complete.mockReturnValue(new Promise<NewItemsOutcome>((resolve) => (finish = resolve)));
      const { ref } = await open('edit', draft());

      press();

      await vi.waitFor(() => expect(complete).toHaveBeenCalled());
      expect(ref.busy()).toBe(true);
      await vi.waitFor(() => expect(buttonByName(dialog(), NAME).getAttribute('aria-busy')).toBe('true'));
      expect(isOff(buttonByName(dialog(), 'Submit for approval'))).toBe(true);
      expect(isOff(buttonByName(dialog(), 'Add line'))).toBe(true);
      expect(await ref.requestClose()).toBe(false);

      finish({ made: 0, left: 1 });
      await vi.waitFor(() => expect(ref.busy()).toBe(false));
      await vi.waitFor(() => expect(buttonByName(dialog(), NAME).getAttribute('aria-busy')).toBeNull());
      expect(isOff(buttonByName(dialog(), 'Submit for approval'))).toBe(false);
      expect(isOff(buttonByName(dialog(), 'Add line'))).toBe(false);
    });

    it('is not asked twice at once', async () => {
      complete.mockReturnValue(new Promise<NewItemsOutcome>(() => undefined));
      await open('edit', draft());

      press();
      press();
      await settle();

      expect(complete).toHaveBeenCalledOnce();
    });

    it('tells the windows when it has gone, and does not read the RFQ again for a window that is not there', async () => {
      let finish: (outcome: NewItemsOutcome) => void = () => undefined;
      complete.mockReturnValue(new Promise<NewItemsOutcome>((resolve) => (finish = resolve)));
      await open('edit', draft());
      press();
      await vi.waitFor(() => expect(complete).toHaveBeenCalled());
      const stillHere = complete.mock.calls[0][1] as () => boolean;
      expect(stillHere()).toBe(true);

      await closeAll();
      expect(stillHere()).toBe(false);

      finish({ made: 1, left: 0 });
      await settle();
      expect(get).not.toHaveBeenCalled();
    });
  });

  it('has no accessibility violations with the button on the Items tab', async () => {
    await open('edit', draft());
    tab('Items').click();
    await vi.waitFor(() => expect(selectedTab()).toContain('Items'));

    await expectNoAxeViolations(dialog());
  });
});
