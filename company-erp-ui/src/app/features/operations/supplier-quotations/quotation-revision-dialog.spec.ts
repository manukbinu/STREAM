import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ConfirmService, ModalService } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { quotationDetail, quotationLine, quotationVersion, revisionDraft, waitingRevision } from '../../../../testing/quotation';
import { RfqsApi } from '../rfqs/rfqs-api';
import type { MadeRevisions, RevisionDraft } from './quotation-models';
import { QuotationRevisionDialog, aboutRevision, withReplyBy, type RevisionDialogData, type RevisionDialogResult } from './quotation-revision-dialog';
import { QuotationsApi } from './quotations-api';
import { addedRow, askedOf, rowsOf } from './revision-rows';

const refusal = (status: number, code: string, message: string, errors: Record<string, string[]> = {}) => throwError(() => new ApiError(status, code, message, errors));

describe('withReplyBy', () => {
  it('follows the day in the words the text started with', () => {
    expect(withReplyBy('Reply by 12 January 2027.', '2027-01-12', '2027-02-01')).toBe('Reply by 1 February 2027.');
    expect(withReplyBy('Reply by 12 January 2027.', '2027-01-12', null)).toBe('Reply as soon as possible.');
    expect(withReplyBy('Reply as soon as possible.', null, '2027-02-01')).toBe('Reply by 1 February 2027.');
  });

  it('leaves a message alone in which the person says it in their own way, or says it twice', () => {
    expect(withReplyBy('Reply before the holidays.', '2027-01-12', '2027-02-01')).toBe('Reply before the holidays.');
    const twice = 'Reply by 12 January 2027. Again: by 12 January 2027.';
    expect(withReplyBy(twice, '2027-01-12', '2027-02-01')).toBe(twice);
  });
});

describe('aboutRevision', () => {
  it('tells what is wrong with an item by its number, counted among the items that were sent', () => {
    const [one, two] = rowsOf([quotationLine(1), quotationLine(2)]);
    const rows = [{ ...one, leftOut: true }, two, addedRow([one, two], askedOf(quotationLine(9)))];

    expect(aboutRevision({ 'lines[0].quantity': ['It must be above zero.'], 'lines[1].unitId': ['It is gone.'], 'lines[0].unitId': ['It is gone too.'], subject: ['It is too long.'] }, rows, true)).toEqual({
      'Item 2': ['Item 2: It must be above zero.', 'Item 2: It is gone too.'],
      'The added item': ['The added item: It is gone.'],
      subject: ['It is too long.'],
    });
  });

  it('says what is wrong with the message beside the note when the revision is only recorded', () => {
    expect(aboutRevision({ body: ['It is too long.'] }, [], false)).toEqual({ note: ['It is too long.'] });
    expect(aboutRevision({ body: ['It is too long.'] }, [], true)).toEqual({ body: ['It is too long.'] });
  });
});

describe('QuotationRevisionDialog', () => {
  const addRevision = vi.fn<QuotationsApi['addRevision']>();
  const ask = vi.fn<ConfirmService['ask']>();
  const made: MadeRevisions = {
    made: [{ quotationId: 5, quotationNumber: 'SQ-26-00001', supplierId: 3, supplierCode: 'SED-S003', supplierName: 'Example Supplies LLC', number: 1, toBeSent: true, warningCount: 0 }],
    quotation: quotationDetail({ versions: [quotationVersion(0), waitingRevision(1)] }),
  };

  beforeEach(() => {
    addRevision.mockReset().mockReturnValue(of(made));
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        { provide: QuotationsApi, useValue: { addRevision } },
        { provide: RfqsApi, useValue: { units: () => of([{ id: 7, code: 'EA', name: 'Each' }]), findItems: () => of([]) } },
        { provide: ConfirmService, useValue: { ask } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  /** The window that is on top. */
  const dialog = () => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')].at(-1) as HTMLElement;
  const radio = (name: string) => [...dialog().querySelectorAll<HTMLElement>('label')].find((label) => textOf(label).startsWith(name))?.querySelector('input') as HTMLInputElement;

  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function open(draft: Partial<RevisionDraft> = {}, mayRecord = true) {
    const ref = TestBed.inject(ModalService).open<QuotationRevisionDialog, RevisionDialogResult, RevisionDialogData>(QuotationRevisionDialog, {
      title: 'Revision 1 of SQ-26-00001',
      mode: 'create',
      size: 'xl',
      data: { quotation: quotationDetail(), draft: revisionDraft(draft), mayRecord },
    });
    const closed = vi.fn();
    ref.closed.subscribe(closed);
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
    await settle();
    return closed;
  }

  const press = async (name: string) => {
    buttonByName(dialog(), name).click();
    await settle();
  };

  it('starts from the latest version, with the words, the terms, the items and the other suppliers', async () => {
    await open();

    expect(radio('Send it to SED-S003 · Example Supplies LLC').checked).toBe(true);
    expect(fieldByLabel(dialog(), 'Subject').value).toBe('RFQ-26-00001, Revision 1');
    expect(fieldByLabel(dialog(), 'Message').value).toContain('Please quote again.');
    expect(fieldByLabel(dialog(), 'Currency').value).toBe('USD');
    expect(fieldByLabel(dialog(), 'Delivery terms').value).toBe('FCA');
    expect(dialog().querySelectorAll('tbody tr').length).toBe(2);
    expect(textOf(dialog())).toContain('SED-S008 · Sample Trading FZE');
    expect(textOf(dialog())).toContain('Revision 1. It has not answered yet.');
    expect(fieldByLabel(dialog(), 'SED-S009').disabled).toBe(true);
    expect(textOf(dialog())).toContain('This supplier has no email address on record.');
    await expectNoAxeViolations(dialog());
  });

  it('asks before it is made, naming the supplier, and is made with what the person wrote', async () => {
    const closed = await open();
    typeInto(fieldByLabel(dialog(), 'Subject'), 'RFQ-26-00001: new quantities');
    typeInto(fieldByLabel(dialog(), 'Delivery terms'), 'EXW');
    await settle();

    await press('Leave out, item 2');
    await press('Send the revision');

    expect(ask).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({
        title: 'Send Revision 1?',
        message: 'The revision for RFQ-26-00001 will be emailed to SED-S003 · Example Supplies LLC. It goes out from the company\'s mailbox, at once, and it cannot be called back.',
        confirmLabel: 'Send',
        cancelLabel: 'Not yet',
      }),
    );
    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith({ made, acknowledged: false }));
    expect(addRevision).toHaveBeenCalledExactlyOnceWith(5, {
      after: 0,
      send: true,
      subject: 'RFQ-26-00001: new quantities',
      body: 'Please quote again. Reply by 12 January 2027.',
      replyBy: '2027-01-12',
      currency: 'USD',
      deliveryTerms: 'EXW',
      lines: [expect.objectContaining({ number: 1, quantity: 10 })],
      alsoSupplierIds: [],
      acknowledgeWarnings: false,
    });
  });

  it('makes nothing when the person says not yet, and keeps what they wrote', async () => {
    ask.mockResolvedValue(false);
    const closed = await open();
    typeInto(fieldByLabel(dialog(), 'Delivery terms'), 'EXW');

    await press('Send the revision');

    expect(addRevision).not.toHaveBeenCalled();
    expect(closed).not.toHaveBeenCalled();
    expect(textOf(dialog())).toContain('Nothing was made or sent. The revision is still here as you wrote it.');
    expect(fieldByLabel(dialog(), 'Delivery terms').value).toBe('EXW');
  });

  it('goes to the other suppliers that are ticked, and names them all before', async () => {
    await open();

    fieldByLabel(dialog(), 'SED-S008').click();
    await settle();
    await press('Send to 2 suppliers');

    expect(ask).toHaveBeenCalledWith(
      expect.objectContaining({
        title: 'Send the revision to 2 suppliers?',
        message:
          'The revision for RFQ-26-00001 will be emailed to SED-S003 · Example Supplies LLC and SED-S008 · Sample Trading FZE. Each gets a mail of its own from the company\'s mailbox, at once, and it cannot be called back.',
      }),
    );
    expect(addRevision.mock.calls[0][1].alsoSupplierIds).toEqual([8]);
  });

  it('is only recorded without a mail: no words for the supplier, nobody else, and no question before', async () => {
    const closed = await open();
    fieldByLabel(dialog(), 'SED-S008').click();
    radio('Only record it').click();
    await settle();

    expect([...dialog().querySelectorAll('label')].map((label) => textOf(label)).some((words) => words.startsWith('Subject') || words.startsWith('SED-S008'))).toBe(false);
    await expectNoAxeViolations(dialog());
    typeInto(fieldByLabel(dialog(), 'Note'), 'Agreed by telephone.');
    await press('Record the revision');

    await vi.waitFor(() => expect(closed).toHaveBeenCalled());
    expect(ask).not.toHaveBeenCalled();
    expect(addRevision).toHaveBeenCalledWith(5, expect.objectContaining({ send: false, subject: null, body: 'Agreed by telephone.', alsoSupplierIds: [] }));
  });

  it('is only to be recorded where the supplier cannot be written to, and says why', async () => {
    await open({ canSend: false, cannotSendBecause: 'This supplier has no email address on record.', others: [] });

    expect(radio('Send it to').disabled).toBe(true);
    expect(radio('Only record it').checked).toBe(true);
    expect(textOf(dialog())).toContain('This supplier has no email address on record.');
    expect(buttonByName(dialog(), 'Record the revision').disabled).toBe(false);
  });

  it('is only to be sent by a person who may send and not change', async () => {
    await open({}, false);

    expect(radio('Only record it').disabled).toBe(true);
    expect(textOf(dialog())).toContain('You may not change supplier quotations.');
  });

  it('has the RFQ number in its subject: the answer is found by it', async () => {
    await open();
    typeInto(fieldByLabel(dialog(), 'Subject'), 'New quantities');

    await press('Send the revision');

    expect(textOf(dialog())).toContain('The subject must contain the RFQ number RFQ-26-00001, so that the answer can be found.');
    expect(ask).not.toHaveBeenCalled();
  });

  it('asks for something: a revision without items is none', async () => {
    await open();
    await press('Leave out, item 1');
    await press('Leave out, item 2');

    await press('Send the revision');

    expect(textOf(dialog())).toContain('Every item is left out. Put one back, or add what you ask for now.');
    expect(ask).not.toHaveBeenCalled();
  });

  it('asks about the customer\'s name before anything is made, and says that the person said yes', async () => {
    addRevision.mockReturnValueOnce(refusal(409, 'supplier_quotation.needs_acknowledgement', 'The subject names the customer.')).mockReturnValueOnce(of(made));
    const closed = await open();

    await press('Send the revision');

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith({ made, acknowledged: true }));
    expect(ask.mock.calls[1][0]).toEqual(expect.objectContaining({ title: 'Send it although it names the customer?', message: 'The subject names the customer.', confirmLabel: 'Send as it is' }));
    expect(addRevision.mock.calls.map(([, input]) => input.acknowledgeWarnings)).toEqual([false, true]);
  });

  it('makes nothing when the person would rather change the words that name the customer', async () => {
    addRevision.mockReturnValue(refusal(409, 'supplier_quotation.needs_acknowledgement', 'The subject names the customer.'));
    ask.mockResolvedValueOnce(true).mockResolvedValueOnce(false);
    await open();

    await press('Send the revision');

    expect(textOf(dialog())).toContain('Change the words that name the customer, then send it.');
    expect(addRevision).toHaveBeenCalledTimes(1);
  });

  it('says what the server refused: beside the field, by the item, or above', async () => {
    addRevision.mockReturnValueOnce(refusal(400, 'validation', 'x', { subject: ['The subject is too long.'], 'lines[1].quantity': ['It must be above zero.'], alsoSupplierIds: ['SED-S008 has a revision that waits.'] }));
    await open();
    await press('Send the revision');
    for (const words of ['The subject is too long.', 'Item 2: It must be above zero.', 'SED-S008 has a revision that waits.']) {
      expect(textOf(dialog())).toContain(words);
    }

    addRevision.mockReturnValueOnce(refusal(409, 'supplier_quotation.newer_version', 'Revision 1 was made meanwhile. Look at it first.'));
    await press('Send the revision');
    expect(textOf(dialog())).toContain('Revision 1 was made meanwhile. Look at it first.');
  });

  describe('one item, over the window of the quotation', () => {
    @Component({ template: 'The quotation' })
    class QuotationWindow {}

    /** As a person has it: the revision lies over the window of the quotation, and two windows over one another is all there may be. */
    async function openOver() {
      TestBed.inject(ModalService).open(QuotationWindow, { title: 'SQ-26-00001', mode: 'view' });
      const closed = await open();
      expect(windows()).toBe(2);
      return closed;
    }

    const windows = () => document.querySelectorAll('[role="dialog"]').length;
    const items = () => [...dialog().querySelectorAll<HTMLElement>('tbody tr')].map((row) => textOf(row));
    const enter = async (field: HTMLElement) => {
      field.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
      await settle();
    };

    it('is changed and added in the window itself, and Enter in it sends nothing', async () => {
      await openOver();

      await press('Change, item 2');
      expect(windows()).toBe(2);
      typeInto(fieldByLabel(dialog(), 'Quantity'), '25');
      await enter(fieldByLabel(dialog(), 'Quantity'));
      expect(items()[1]).toContain('25 EA');
      expect(items()[1]).toContain('Quantity was 20');

      await press('Add item');
      expect(windows()).toBe(2);
      typeInto(fieldByLabel(dialog(), 'Description'), 'Mounting kit');
      typeInto(fieldByLabel(dialog(), 'Quantity'), '1');
      await press('Add item');
      expect(items()[2]).toContain('Mounting kit');

      expect(ask).not.toHaveBeenCalled();
      expect(addRevision).not.toHaveBeenCalled();
    });

    it('is taken along when the revision is sent while it is still open', async () => {
      const closed = await openOver();
      await press('Change, item 1');
      typeInto(fieldByLabel(dialog(), 'Quantity'), '12');

      await press('Send the revision');

      await vi.waitFor(() => expect(closed).toHaveBeenCalled());
      expect(addRevision.mock.calls[0][1].lines).toEqual([expect.objectContaining({ number: 1, quantity: 12 }), expect.objectContaining({ number: 2, quantity: 20 })]);
    });

    it('keeps the revision from being sent while something in it is wrong, and has the keyboard there', async () => {
      await openOver();
      await press('Change, item 1');
      typeInto(fieldByLabel(dialog(), 'Quantity'), 'a dozen');

      await press('Send the revision');

      expect(ask).not.toHaveBeenCalled();
      expect(addRevision).not.toHaveBeenCalled();
      expect(document.activeElement).toBe(fieldByLabel(dialog(), 'Quantity'));
    });

    it('is unsaved work while something is typed in it: closing the window asks', async () => {
      const closed = await openOver();
      const question = () => document.querySelector<HTMLElement>('[role="alertdialog"]');
      await press('Change, item 1');
      typeInto(fieldByLabel(dialog(), 'Quantity'), '12');
      await settle();

      await press('Close');
      await vi.waitFor(() => expect(question()).not.toBeNull());
      expect(textOf(question() as HTMLElement)).toContain('Discard changes?');
      buttonByName(question() as HTMLElement, 'Keep editing').click();
      await vi.waitFor(() => expect(question()).toBeNull());
      await settle();
      expect(fieldByLabel(dialog(), 'Quantity').value).toBe('12');

      // Taken back, there is nothing left to lose.
      await press('Cancel changing this item');
      await press('Close');
      await vi.waitFor(() => expect(closed).toHaveBeenCalled());
      expect(question()).toBeNull();
    });
  });

  describe('the day to reply by', () => {
    const pick = async (day: string) => {
      typeInto(fieldByLabel(dialog(), 'Reply by'), day);
      await settle();
    };
    const message = () => fieldByLabel(dialog(), 'Message').value;

    it('is the same in the message as in the field, also after there was none', async () => {
      await open();

      await pick('2027-02-01');
      expect(message()).toBe('Please quote again. Reply by 1 February 2027.');

      await pick('');
      expect(message()).toBe('Please quote again. Reply as soon as possible.');

      await pick('2027-03-02');
      expect(message()).toBe('Please quote again. Reply by 2 March 2027.');
      expect(textOf(dialog())).not.toContain('The message does not say this day.');
    });

    it('is not followed while it is half typed', async () => {
      await open({ body: 'We need this as soon as possible. Reply by 12 January 2027.' });

      // A year with too many digits is no day: what the field holds meanwhile is nothing.
      await pick('12027-02-01');
      expect(message()).toBe('We need this as soon as possible. Reply by 12 January 2027.');

      await pick('2027-02-01');
      expect(message()).toBe('We need this as soon as possible. Reply by 1 February 2027.');
    });

    it('is pointed out when the message, in the person\'s own words, says another', async () => {
      await open();
      typeInto(fieldByLabel(dialog(), 'Message'), 'Please answer before the holidays.');
      await settle();
      expect(textOf(dialog())).toContain('The message does not say this day. Write it there too.');

      typeInto(fieldByLabel(dialog(), 'Message'), 'Please answer before 12 Jan 2027.');
      await settle();
      expect(textOf(dialog())).not.toContain('The message does not say this day.');
    });
  });
});
