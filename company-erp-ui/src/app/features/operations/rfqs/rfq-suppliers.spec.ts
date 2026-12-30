import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ApiError, FileDownloads } from '@erp/core';
import { ConfirmService, ModalRef, NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { CAME_BACK, enquiryLine, enquiryPlan, enquirySender, enquirySupplier } from '../../../../testing/rfq';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { ComparisonOpener } from '../price-comparisons/comparison-opener';
import type { RfqEnquiryPlan } from './rfq-enquiry-models';
import { RfqSuppliers } from './rfq-suppliers';
import { RfqsApi } from './rfqs-api';

const RFQ = { id: 7, number: 'RFQ-26-00001' };
const SEND_OK = { status: 'sent', canBeSent: false, sentAt: '2026-12-13T09:41:00+00:00', sentByName: 'Ada Lovelace' } as const;

/** How the suppliers of the plan are called on screen, by their IDs. */
const NAMES: Readonly<Record<string, string>> = { 'SED-S003': 'SED-S003 · Example Supplies LLC', 'SED-S008': 'SED-S008 · Sample Trading FZE' };

const refusal = (status: number, code: string, message = 'The server says so.', errors: Record<string, string[]> = {}) => throwError(() => new ApiError(status, code, message, errors));

@Component({
  imports: [RfqSuppliers],
  template: `<erp-rfq-suppliers [rfq]="rfq" [active]="active()" (planChanged)="changed.push($event)" (dirtyChange)="dirtied.push($event)" />`,
})
class Host {
  readonly rfq = RFQ;
  readonly active = signal(true);
  readonly changed: RfqEnquiryPlan[] = [];
  readonly dirtied: boolean[] = [];
}

describe('RfqSuppliers', () => {
  const enquiryPlanCall = vi.fn<RfqsApi['enquiryPlan']>();
  const saveEnquiryPlan = vi.fn<RfqsApi['saveEnquiryPlan']>();
  const sendEnquiry = vi.fn<RfqsApi['sendEnquiry']>();
  const senderCall = vi.fn<RfqsApi['enquirySender']>();
  const download = vi.fn<FileDownloads['download']>();
  const ask = vi.fn<ConfirmService['ask']>();
  const compare = vi.fn<ComparisonOpener['open']>();
  /** What the window around the tab holds that is not saved, apart from the tab. */
  const unsaved = signal(false);
  let mayCompare = true;

  beforeEach(() => {
    compare.mockReset().mockResolvedValue(null);
    unsaved.set(false);
    mayCompare = true;
    enquiryPlanCall.mockReset().mockReturnValue(of(enquiryPlan()));
    saveEnquiryPlan.mockReset().mockImplementation((_id, input) => of(enquiryPlan({ subject: input.subject, body: input.body, replyBy: input.replyBy, version: input.version + 1 })));
    sendEnquiry.mockReset();
    senderCall.mockReset().mockReturnValue(of(enquirySender()));
    download.mockReset().mockResolvedValue('RFQ-26-00001 enquiry SED-S003.pdf');
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        {
          provide: RfqsApi,
          useValue: {
            enquiryPlan: enquiryPlanCall,
            enquirySender: senderCall,
            saveEnquiryPlan,
            sendEnquiry,
            enquirySheetUrl: (rfq: number, enquiry: number) => `/api/v1/operations/rfqs/${rfq}/enquiries/${enquiry}/sheet`,
          },
        },
        { provide: FileDownloads, useValue: { download } },
        { provide: ConfirmService, useValue: { ask } },
        { provide: ComparisonOpener, useValue: { open: compare } },
        { provide: ModalRef, useValue: { dirty: unsaved } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => code !== OPERATIONS_PERMISSIONS.priceComparison.view || mayCompare } },
      ],
    });
  });

  afterEach(() => {
    document.body.innerHTML = '';
  });

  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function open(active = true) {
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    fixture.componentInstance.active.set(active);
    fixture.detectChanges();
    await settle();
    return { fixture, host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
  }

  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const alerts = (element: HTMLElement) => [...element.querySelectorAll('erp-alert')].map((alert) => textOf(alert));
  const cards = (element: HTMLElement) => [...element.querySelectorAll('erp-rfq-supplier-card')] as HTMLElement[];
  const codes = (element: HTMLElement) => cards(element).map((card) => textOf(card.querySelector('.title') as HTMLElement));
  const press = async (element: HTMLElement, name: string) => {
    buttonByName(element, name).click();
    await settle();
  };
  const type = async (element: HTMLElement, label: string, value: string) => {
    typeInto(fieldByLabel(element, label), value);
    await settle();
  };
  const boxesOf = (card: HTMLElement) => [...card.querySelectorAll<HTMLInputElement>('input[type="checkbox"]:not([role="switch"])')];

  describe('being asked for', () => {
    it('does not ask the server for anything until the tab is the one that is shown, and asks once when it is', async () => {
      const { fixture, host } = await open(false);
      expect(enquiryPlanCall).not.toHaveBeenCalled();
      expect(senderCall).not.toHaveBeenCalled();

      host.active.set(true);
      fixture.detectChanges();
      await settle();
      host.active.set(false);
      fixture.detectChanges();
      host.active.set(true);
      fixture.detectChanges();
      await settle();

      expect(enquiryPlanCall).toHaveBeenCalledExactlyOnceWith(7);
      expect(senderCall).toHaveBeenCalledTimes(1);
    });

    it('says why it could not, and asks again', async () => {
      enquiryPlanCall.mockReturnValueOnce(refusal(500, 'internal_error', 'Something went wrong on our side.'));
      const { element } = await open();

      expect(textOf(element)).toContain('The suppliers could not be loaded');
      expect(textOf(element)).toContain('Something went wrong on our side.');

      await press(element, 'Try again');
      expect(codes(element)).toEqual(['SED-S003 · Example Supplies LLC', 'SED-S008 · Sample Trading FZE']);
    });

    it('says the suppliers cannot be asked yet when the RFQ is not open for enquiries', async () => {
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ isOpen: false, canSend: false, suppliers: [], uncovered: [], subject: '', body: '' })));
      const { element } = await open();

      expect(textOf(element)).toContain('Not open for enquiries');
      expect(cards(element)).toEqual([]);
    });
  });

  describe('the company\'s mailbox', () => {
    it('is named as where the emails go out from, whoever sends them', async () => {
      const { element } = await open();

      expect(alerts(element)[0]).toBe("Emails go out from quotes@example.test, the company's mailbox. What suppliers answer comes back there.");
    });

    it('says why nothing can be sent, in the server\'s words, and keeps Send waiting', async () => {
      senderCall.mockReturnValue(of(enquirySender({ address: null, name: null, canSend: false, problem: 'The system has no mail service set up. Ask an administrator to set it up.' })));
      const { element } = await open();

      expect(alerts(element)[0]).toContain('Nothing can be sent yet');
      expect(alerts(element)[0]).toContain('The system has no mail service set up. Ask an administrator to set it up.');
      expect(textOf(element)).toContain('Nothing can be sent yet. Why is said at the top.');
      expect(buttonByName(element, 'Send to all that are ready (2)').getAttribute('aria-disabled') === 'true' || buttonByName(element, 'Send to all that are ready (2)').disabled).toBe(true);
    });

    it('sends nobody to a mail page of their own: enquiries no longer go through it', async () => {
      senderCall.mockReturnValue(of(enquirySender({ canSend: false, problem: null })));
      const { element } = await open();

      expect(alerts(element)[0]).toContain('The mailbox enquiries go out from is not set up.');
      expect(element.querySelector('a[href*="mail"]')).toBeNull();
    });

    it('says when it could not be looked at, asks again, and does not stop anything meanwhile', async () => {
      senderCall.mockReturnValueOnce(refusal(500, 'internal_error', 'The server is busy.'));
      const { element } = await open();

      expect(alerts(element)[0]).toContain('The mailbox enquiries go out from could not be looked at: The server is busy.');
      expect(buttonByName(element, 'Send to supplier SED-S003 · Example Supplies LLC').disabled).toBe(false);

      await press(element, 'Try again');
      expect(alerts(element)[0]).toContain('Emails go out from quotes@example.test');
    });
  });

  describe('what is shown', () => {
    it('is the words every supplier is told, the day to reply by, a card for each supplier by its ID, and the lines nobody can be asked about', async () => {
      const { element } = await open();

      expect((fieldByLabel(element, 'Subject') as HTMLInputElement).value).toBe('Request for quotation RFQ-26-00001');
      expect((fieldByLabel(element, 'Message') as HTMLTextAreaElement).value).toBe('Please quote for the items in the attached sheet.');
      expect((fieldByLabel(element, 'Reply by') as HTMLInputElement).value).toBe('2027-01-15');
      expect(textOf(element)).toContain('It must contain the RFQ number, RFQ-26-00001, so that the replies can be found.');
      expect(codes(element)).toEqual(['SED-S003 · Example Supplies LLC', 'SED-S008 · Sample Trading FZE']);
      expect(textOf(element)).toContain('Lines nobody can be asked about');
      expect(textOf(element)).toContain('Gasket 40 mm');
      expect(textOf(element)).toContain('No supplier: name one on the item');
    });

    it('shows no uncovered lines card when every line can be asked about', async () => {
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ uncovered: [] })));
      const { element } = await open();

      expect(textOf(element)).not.toContain('Lines nobody can be asked about');
    });

    it('says there is nobody to ask when no line has a supplier', async () => {
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ suppliers: [], uncovered: [{ rfqLineId: 31, lineNumber: 1, description: 'Bolt', reason: 'no_item' }] })));
      const { element } = await open();

      expect(textOf(element)).toContain('No supplier to ask');
      expect(textOf(element)).toContain('No item yet');
      expect(buttonByName(element, 'Save').disabled).toBe(true);
    });

    it('can only be looked at by a person who may not change the plan, and has nothing to press that would change it', async () => {
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ canSend: false })));
      const { element } = await open();

      expect(textOf(element)).toContain('You can look at the suppliers. You may not change them or send anything.');
      expect([...element.querySelectorAll('button')].map((button) => textOf(button))).not.toContain('Save');
      expect(textOf(element)).not.toContain('Send to all that are ready');
      expect([...element.querySelectorAll('button')].some((button) => (button.getAttribute('aria-label') ?? '').startsWith('Send to supplier'))).toBe(true);
      expect(buttonByName(element, 'Send to supplier SED-S003 · Example Supplies LLC').disabled || buttonByName(element, 'Send to supplier SED-S003 · Example Supplies LLC').getAttribute('aria-disabled') === 'true').toBe(true);
    });
  });

  describe('deciding', () => {
    it('has nothing to save until something is changed, and then says so and tells the window', async () => {
      const { element, host } = await open();
      expect(buttonByName(element, 'Save').disabled).toBe(true);
      expect(textOf(element)).toContain('Nothing is sent yet.');

      await type(element, 'Subject', 'Changed RFQ-26-00001');

      expect(buttonByName(element, 'Save').disabled).toBe(false);
      expect(textOf(element)).toContain('You have changes that are not saved yet.');
      expect(host.dirtied).toEqual([false, true]);
    });

    it('is changed too when a line is left out of a supplier', async () => {
      const { element } = await open();

      boxesOf(cards(element)[0])[1].click();
      await settle();

      expect(buttonByName(element, 'Save').disabled).toBe(false);
    });

    it('goes back to what is saved when the changes are discarded', async () => {
      const { element, host } = await open();
      await type(element, 'Subject', 'Changed RFQ-26-00001');
      boxesOf(cards(element)[0])[1].click();
      await settle();

      await press(element, 'Discard changes');

      expect((fieldByLabel(element, 'Subject') as HTMLInputElement).value).toBe('Request for quotation RFQ-26-00001');
      expect(boxesOf(cards(element)[0]).map((box) => box.checked)).toEqual([true, true]);
      expect(host.dirtied.at(-1)).toBe(false);
    });

    it('puts the standard words in the subject and the message, and has none to put when they are there', async () => {
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ subject: 'Our own RFQ-26-00001', body: 'Our own words.', hasSavedText: true, defaultSubject: 'Request for quotation RFQ-26-00001', defaultBody: 'The standard words.' })));
      const { element } = await open();
      expect(buttonByName(element, 'Use the standard text').disabled).toBe(false);

      await press(element, 'Use the standard text');

      expect((fieldByLabel(element, 'Subject') as HTMLInputElement).value).toBe('Request for quotation RFQ-26-00001');
      expect((fieldByLabel(element, 'Message') as HTMLTextAreaElement).value).toBe('The standard words.');
      expect(buttonByName(element, 'Use the standard text').disabled).toBe(true);
      expect(buttonByName(element, 'Save').disabled).toBe(false);
    });

    it('says the subject must hold the number, beside it, and sends nothing', async () => {
      const { element } = await open();
      await type(element, 'Subject', 'No number here');

      await press(element, 'Save');

      expect(textOf(element)).toContain('The subject must contain the RFQ number RFQ-26-00001, so that the replies can be found.');
      expect(saveEnquiryPlan).not.toHaveBeenCalled();
    });

    it('says a message is needed, and sends nothing', async () => {
      const { element } = await open();
      await type(element, 'Message', '');

      await press(element, 'Save');

      expect(textOf(element)).toContain('Message is required.');
      expect(saveEnquiryPlan).not.toHaveBeenCalled();
    });

    it('keeps Enter in a line of text from saving the window around the tab, and leaves it a new line in the message', async () => {
      const { element } = await open();
      const field = fieldByLabel(element, 'Subject');
      const press = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });

      field.dispatchEvent(press);

      expect(press.defaultPrevented).toBe(true);
      const area = fieldByLabel(element, 'Message');
      const newline = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
      area.dispatchEvent(newline);
      expect(newline.defaultPrevented).toBe(false);
    });

    it('needs words of its own for a supplier that is given them, with the number in the subject', async () => {
      const { element } = await open();
      (cards(element)[0].querySelector('erp-switch input') as HTMLInputElement).click();
      await settle();
      const subject = cards(element)[0].querySelector('erp-text-input input') as HTMLInputElement;
      typeInto(subject, 'Own words, no number');
      await settle();

      await press(element, 'Save');

      expect(textOf(cards(element)[0])).toContain('The subject must contain the RFQ number RFQ-26-00001');
      expect(saveEnquiryPlan).not.toHaveBeenCalled();
    });
  });

  describe('saving', () => {
    it('sends the whole decision with the version it was read at, and says so', async () => {
      const { element, host } = await open();
      await type(element, 'Subject', 'Changed RFQ-26-00001');
      boxesOf(cards(element)[1])[0].click();
      await settle();

      await press(element, 'Save');

      expect(saveEnquiryPlan).toHaveBeenCalledWith(7, {
        version: 6,
        subject: 'Changed RFQ-26-00001',
        body: 'Please quote for the items in the attached sheet.',
        replyBy: '2027-01-15',
        suppliers: [
          { supplierId: 3, lineIds: [31, 32], subject: null, body: null },
          { supplierId: 8, lineIds: [32], subject: null, body: null },
        ],
      });
      expect(toasts()).toContain('The suppliers are saved.');
      expect(host.changed).toHaveLength(1);
      expect(host.changed[0].version).toBe(7);
      expect(buttonByName(element, 'Save').disabled).toBe(true);
    });

    it('sends the day to reply by as nothing when it is cleared, and a supplier\'s own words as its own', async () => {
      const { element } = await open();
      typeInto(fieldByLabel(element, 'Reply by'), '');
      await settle();
      (cards(element)[0].querySelector('erp-switch input') as HTMLInputElement).click();
      await settle();
      typeInto(cards(element)[0].querySelector('erp-text-input input') as HTMLInputElement, 'Own RFQ-26-00001 enquiry');
      typeInto(cards(element)[0].querySelector('erp-textarea textarea') as HTMLTextAreaElement, 'Own words.');
      await settle();

      await press(element, 'Save');

      const input = saveEnquiryPlan.mock.calls[0][1];
      expect(input.replyBy).toBeNull();
      expect(input.suppliers[0]).toEqual({ supplierId: 3, lineIds: [31, 32], subject: 'Own RFQ-26-00001 enquiry', body: 'Own words.' });
    });

    it('leaves out a supplier that is asked about no line', async () => {
      const { element } = await open();
      for (const box of boxesOf(cards(element)[0])) {
        box.click();
      }
      await settle();

      await press(element, 'Save');

      expect(saveEnquiryPlan.mock.calls[0][1].suppliers.map((supplier) => supplier.supplierId)).toEqual([8]);
    });

    it('places what the server says about the subject beside it, and the rest in an alert', async () => {
      saveEnquiryPlan.mockReturnValue(refusal(400, 'rfq.enquiry_subject_invalid', 'Check it.', { subject: ['The subject is one line.'], other: ['Something else.'] }));
      const { element } = await open();
      await type(element, 'Subject', 'Changed RFQ-26-00001');

      await press(element, 'Save');

      expect(textOf(element)).toContain('The subject is one line.');
      expect(alerts(element).join(' ')).toContain('Something else.');
    });

    it('shows what the server holds, and says so, when the RFQ was changed since it was read', async () => {
      saveEnquiryPlan.mockReturnValue(refusal(409, 'conflict.stale_record', 'The record was changed by someone else.'));
      const { element } = await open();
      await type(element, 'Subject', 'Changed RFQ-26-00001');
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ subject: 'Saved elsewhere RFQ-26-00001', version: 9 })));

      await press(element, 'Save');

      expect(alerts(element).join(' ')).toContain('The RFQ was changed since this tab was read.');
      expect((fieldByLabel(element, 'Subject') as HTMLInputElement).value).toBe('Saved elsewhere RFQ-26-00001');
    });

    it('says what the server said for another reason, and keeps what was typed', async () => {
      saveEnquiryPlan.mockReturnValue(refusal(500, 'internal_error', 'Something went wrong on our side.'));
      const { element } = await open();
      await type(element, 'Subject', 'Changed RFQ-26-00001');

      await press(element, 'Save');

      expect(alerts(element).join(' ')).toContain('Something went wrong on our side.');
      expect((fieldByLabel(element, 'Subject') as HTMLInputElement).value).toBe('Changed RFQ-26-00001');
    });
  });

  describe('the sheet', () => {
    const preview = async (element: HTMLElement, code: string, format: 'Excel' | 'PDF') => {
      buttonByName(element, `Preview the sheet of ${NAMES[code]}`).click();
      await settle();
      ([...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container [role="menuitem"]')].find((item) => textOf(item).startsWith(format)) as HTMLButtonElement).click();
      await settle();
    };

    it('is saved to the computer as the server names it, for an enquiry that is saved, with nothing saved first', async () => {
      const { element } = await open();

      await preview(element, 'SED-S003', 'PDF');

      expect(saveEnquiryPlan).not.toHaveBeenCalled();
      expect(download).toHaveBeenCalledWith('/api/v1/operations/rfqs/7/enquiries/63/sheet', 'RFQ-26-00001 enquiry SED-S003.pdf', { format: 'pdf' });
      expect(toasts()).toContain('The sheet was saved as RFQ-26-00001 enquiry SED-S003.pdf.');
    });

    it('asks for Excel with the Excel name', async () => {
      const { element } = await open();

      await preview(element, 'SED-S008', 'Excel');

      expect(download).toHaveBeenCalledWith('/api/v1/operations/rfqs/7/enquiries/68/sheet', 'RFQ-26-00001 enquiry SED-S008.xlsx', { format: 'xlsx' });
    });

    it('saves what was changed first, so that the sheet is made from what is decided', async () => {
      const { element } = await open();
      await type(element, 'Subject', 'Changed RFQ-26-00001');

      await preview(element, 'SED-S003', 'PDF');

      expect(saveEnquiryPlan).toHaveBeenCalledTimes(1);
      expect(download).toHaveBeenCalledTimes(1);
    });

    it('saves a supplier that is only offered first, and takes the sheet of the enquiry that made', async () => {
      const offered = enquiryPlan({ suppliers: [enquirySupplier(3, { enquiryId: null, status: 'not_planned' }), enquirySupplier(8)] });
      enquiryPlanCall.mockReturnValue(of(offered));
      saveEnquiryPlan.mockReturnValue(of(enquiryPlan({ version: 7 })));
      const { element } = await open();

      await preview(element, 'SED-S003', 'PDF');

      expect(saveEnquiryPlan).toHaveBeenCalledTimes(1);
      expect(download).toHaveBeenCalledWith('/api/v1/operations/rfqs/7/enquiries/63/sheet', expect.any(String), { format: 'pdf' });
    });

    it('does not make a sheet when saving was refused, and says why', async () => {
      saveEnquiryPlan.mockReturnValue(refusal(500, 'internal_error', 'Something went wrong on our side.'));
      const { element } = await open();
      await type(element, 'Subject', 'Changed RFQ-26-00001');

      await preview(element, 'SED-S003', 'PDF');

      expect(download).not.toHaveBeenCalled();
      expect(alerts(element).join(' ')).toContain('Something went wrong on our side.');
    });

    it('says what the server said when the sheet could not be made, on the card of the supplier', async () => {
      download.mockRejectedValue(new ApiError(404, 'rfq_enquiry.not_found', 'That enquiry was not found.'));
      const { element } = await open();

      await preview(element, 'SED-S003', 'PDF');

      expect(textOf(cards(element)[0])).toContain('That enquiry was not found. The suppliers are shown again as they are now.');
      expect(enquiryPlanCall).toHaveBeenCalledTimes(2);
    });
  });

  describe('sending one', () => {
    const sendTo = async (element: HTMLElement, code: string) => {
      buttonByName(element, `Send to supplier ${NAMES[code]}`).click();
      await settle();
    };
    const sentPlan = (version = 7) => enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3, SEND_OK), enquirySupplier(8)], version });

    it('asks first, naming the RFQ, the supplier by its ID and name and the address it goes from, and sends nothing when the person says not yet', async () => {
      ask.mockResolvedValue(false);
      const { element } = await open();

      await sendTo(element, 'SED-S003');

      expect(ask).toHaveBeenCalledWith(
        expect.objectContaining({
          title: 'Send this enquiry?',
          message: 'The enquiry for RFQ-26-00001 will be emailed to supplier SED-S003 · Example Supplies LLC, from quotes@example.test. It goes at once and cannot be called back.',
          confirmLabel: 'Send',
        }),
      );
      expect(sendEnquiry).not.toHaveBeenCalled();
    });

    it('leaves the address out of the question when it is not known', async () => {
      senderCall.mockReturnValue(refusal(500, 'internal_error', 'The server is busy.'));
      ask.mockResolvedValue(false);
      const { element } = await open();

      await sendTo(element, 'SED-S003');

      expect(ask.mock.calls[0][0].message).toBe('The enquiry for RFQ-26-00001 will be emailed to supplier SED-S003 · Example Supplies LLC. It goes at once and cannot be called back.');
    });

    it('sends it, says so, shows the new standing and tells the window', async () => {
      sendEnquiry.mockReturnValue(of(sentPlan()));
      const { element, host } = await open();

      await sendTo(element, 'SED-S003');

      expect(sendEnquiry).toHaveBeenCalledWith(7, 63, false);
      expect(toasts()).toContain('The enquiry was sent to supplier SED-S003 · Example Supplies LLC.');
      expect(textOf(cards(element)[0])).toContain('Sent');
      expect(textOf(cards(element)[0])).toContain('by Ada Lovelace');
      expect(host.changed.at(-1)?.rfqStatus).toBe('sent');
      expect(textOf(element)).toContain('1 of 2 sent.');
    });

    it('saves what was changed first, and then sends', async () => {
      sendEnquiry.mockReturnValue(of(sentPlan(8)));
      const { element } = await open();
      await type(element, 'Subject', 'Changed RFQ-26-00001');

      await sendTo(element, 'SED-S003');

      expect(saveEnquiryPlan).toHaveBeenCalledTimes(1);
      expect(sendEnquiry).toHaveBeenCalledTimes(1);
    });

    it('does not send when saving was refused', async () => {
      saveEnquiryPlan.mockReturnValue(refusal(500, 'internal_error', 'Something went wrong on our side.'));
      const { element } = await open();
      await type(element, 'Subject', 'Changed RFQ-26-00001');

      await sendTo(element, 'SED-S003');

      expect(sendEnquiry).not.toHaveBeenCalled();
    });

    it('asks again, naming where, when the customer is named, and sends it only once the person has confirmed', async () => {
      const named = enquirySupplier(3, { warnings: [{ code: 'customer_named', where: 'The subject', message: 'The subject names the customer.' }] });
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ suppliers: [named, enquirySupplier(8)] })));
      sendEnquiry.mockReturnValue(of(sentPlan()));
      const { element } = await open();

      await sendTo(element, 'SED-S003');

      expect(ask).toHaveBeenCalledTimes(2);
      expect(ask.mock.calls[1][0]).toEqual(
        expect.objectContaining({ title: 'The customer is named', message: 'The subject names the customer. Send the enquiry to supplier SED-S003 · Example Supplies LLC all the same?', confirmLabel: 'Send anyway' }),
      );
      expect(sendEnquiry).toHaveBeenCalledWith(7, 63, true);
    });

    it('sends nothing when the person does not confirm that the customer is named', async () => {
      const named = enquirySupplier(3, { warnings: [{ code: 'customer_named', where: 'The subject', message: 'The subject names the customer.' }] });
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ suppliers: [named, enquirySupplier(8)] })));
      ask.mockResolvedValueOnce(true).mockResolvedValueOnce(false);
      const { element } = await open();

      await sendTo(element, 'SED-S003');

      expect(sendEnquiry).not.toHaveBeenCalled();
    });

    it('asks the person to confirm when the server sees the customer named and the tab did not, and sends again with the word', async () => {
      const named = enquirySupplier(3, { warnings: [{ code: 'customer_named', where: 'Line 2, description', message: 'Line 2, description names the customer.' }] });
      sendEnquiry.mockReturnValueOnce(refusal(409, 'rfq_enquiry.needs_acknowledgement', 'The enquiry names the customer.')).mockReturnValueOnce(of(sentPlan()));
      enquiryPlanCall.mockReturnValueOnce(of(enquiryPlan())).mockReturnValue(of(enquiryPlan({ suppliers: [named, enquirySupplier(8)] })));
      const { element } = await open();

      await sendTo(element, 'SED-S003');

      expect(ask).toHaveBeenCalledTimes(2);
      expect(ask.mock.calls[1][0].message).toContain('Line 2, description names the customer.');
      expect(sendEnquiry.mock.calls.map((call) => call[2])).toEqual([false, true]);
    });

    it('says that the mailbox cannot send, in the server\'s words, on the card, and looks at the mailbox again', async () => {
      sendEnquiry.mockReturnValue(refusal(422, 'mail.not_configured', 'The system has no mail service set up. Ask an administrator to set it up.'));
      const { element } = await open();
      senderCall.mockClear();
      senderCall.mockReturnValue(of(enquirySender({ canSend: false, problem: 'Sending is switched off.' })));

      await sendTo(element, 'SED-S003');

      expect(textOf(cards(element)[0])).toContain('The system has no mail service set up. Ask an administrator to set it up.');
      expect(senderCall).toHaveBeenCalledTimes(1);
      expect(alerts(element)[0]).toContain('Sending is switched off.');
    });

    it('sends an enquiry that came back once more, as it was sent', async () => {
      const back = enquirySupplier(3, { status: 'undelivered', sentAt: '2026-12-13T09:41:00+00:00', sentByName: 'Ada Lovelace', attempts: 1, lastError: CAME_BACK });
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [back, enquirySupplier(8, SEND_OK)] })));
      sendEnquiry.mockReturnValue(of(sentPlan()));
      const { element } = await open();
      expect(textOf(element)).toContain('1 of 2 sent. 1 could not be delivered.');
      // Whoever sends the rest does not send it by the way: it would only come back again.
      expect(textOf(element)).toContain('Send to all that are ready (0)');

      buttonByName(element, 'Send again to supplier SED-S003 · Example Supplies LLC').click();
      await settle();

      expect(sendEnquiry).toHaveBeenCalledWith(7, 63, false);
      expect(saveEnquiryPlan).not.toHaveBeenCalled();
    });

    it('says what the mail service said when the delivery failed, on the card', async () => {
      sendEnquiry.mockReturnValue(refusal(422, 'mail.delivery_failed', 'The email could not be sent. The mailbox is full.'));
      const { element } = await open();

      await sendTo(element, 'SED-S003');

      expect(textOf(cards(element)[0])).toContain('The email could not be sent. The mailbox is full.');
      expect(senderCall).toHaveBeenCalledTimes(1);
    });

    it('reads the suppliers again when the enquiry is being sent already', async () => {
      sendEnquiry.mockReturnValue(refusal(409, 'rfq_enquiry.being_sent', 'This enquiry is being sent right now. Check again in a moment.'));
      const { element } = await open();

      await sendTo(element, 'SED-S003');

      expect(textOf(cards(element)[0])).toContain('This enquiry is being sent right now. Check again in a moment.');
      expect(enquiryPlanCall).toHaveBeenCalledTimes(2);
    });

    it('says that nobody knows whether it went when the mail service does not answer, and shows it as on its way', async () => {
      sendEnquiry.mockReturnValue(refusal(422, 'mail.no_answer', 'It is not known whether the email has gone. Try again in a few minutes.'));
      const { element } = await open();
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3, { status: 'sending', attempts: 1 }), enquirySupplier(8)] })));

      await sendTo(element, 'SED-S003');

      expect(textOf(cards(element)[0])).toContain('It is not known whether the email has gone. Try again in a few minutes.');
      expect(textOf(cards(element)[0].querySelector('erp-status-badge') as HTMLElement)).toBe('Sending');
      expect(textOf(buttonByName(element, 'Send again to supplier SED-S003 · Example Supplies LLC'))).toBe('Send again');
    });

    it('does nothing for a person who may not send', async () => {
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ canSend: false })));
      const { element } = await open();

      buttonByName(element, 'Send to supplier SED-S003 · Example Supplies LLC').click();
      await settle();

      expect(ask).not.toHaveBeenCalled();
    });
  });

  describe('sending to all that are ready', () => {
    it('asks first, naming every supplier by its ID, and sends one after another, saying how each went', async () => {
      sendEnquiry
        .mockReturnValueOnce(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3, SEND_OK), enquirySupplier(8)] })))
        .mockReturnValueOnce(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3, SEND_OK), enquirySupplier(8, SEND_OK)] })));
      const { element } = await open();

      await press(element, 'Send to all that are ready (2)');

      expect(ask).toHaveBeenCalledWith(
        expect.objectContaining({
          title: 'Send to all that are ready?',
          message: 'The enquiry for RFQ-26-00001 will be emailed, one after another, to SED-S003 · Example Supplies LLC and SED-S008 · Sample Trading FZE, from quotes@example.test. They go at once and cannot be called back.',
        }),
      );
      expect(sendEnquiry.mock.calls.map((call) => [call[1], call[2]])).toEqual([[63, false], [68, false]]);
      const rows = [...element.querySelectorAll('.bulk-row')].map((row) => textOf(row));
      expect(rows).toEqual(['SED-S003 · Example Supplies LLC Sent Sent', 'SED-S008 · Sample Trading FZE Sent Sent']);
      expect(toasts()).toContain('2 of 2 enquiries sent.');
    });

    it('sends nothing when the person says not yet', async () => {
      ask.mockResolvedValue(false);
      const { element } = await open();

      await press(element, 'Send to all that are ready (2)');

      expect(sendEnquiry).not.toHaveBeenCalled();
    });

    it('leaves a supplier that names the customer for the person to send on its own, and says so', async () => {
      const named = enquirySupplier(3, { warnings: [{ code: 'customer_named', where: 'The subject', message: 'The subject names the customer.' }] });
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ suppliers: [named, enquirySupplier(8)] })));
      sendEnquiry.mockReturnValue(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [named, enquirySupplier(8, SEND_OK)] })));
      const { element } = await open();

      await press(element, 'Send to all that are ready (2)');

      expect(sendEnquiry).toHaveBeenCalledTimes(1);
      expect(sendEnquiry.mock.calls[0][1]).toBe(68);
      const rows = [...element.querySelectorAll('.bulk-row')].map((row) => textOf(row));
      expect(rows[0]).toContain('Names the customer. Send it on its own to confirm.');
      expect(rows[1]).toContain('Sent');
      expect(toasts()).toContain('1 of 2 enquiries sent.');
    });

    it('goes on to the next supplier when one fails, and says why that one failed', async () => {
      sendEnquiry
        .mockReturnValueOnce(refusal(422, 'mail.delivery_failed', 'The email could not be sent. The mailbox is full.'))
        .mockReturnValueOnce(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3), enquirySupplier(8, SEND_OK)] })));
      const { element } = await open();

      await press(element, 'Send to all that are ready (2)');

      const rows = [...element.querySelectorAll('.bulk-row')].map((row) => textOf(row));
      expect(rows[0]).toContain('Failed');
      expect(rows[0]).toContain('The mailbox is full.');
      expect(rows[1]).toContain('Sent');
    });

    it('does not call one failed that may have gone, and goes on to the next', async () => {
      sendEnquiry
        .mockReturnValueOnce(refusal(422, 'mail.no_answer', 'It is not known whether the email has gone.'))
        .mockReturnValueOnce(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3, { status: 'sending' }), enquirySupplier(8, SEND_OK)] })));
      const { element } = await open();

      await press(element, 'Send to all that are ready (2)');

      const rows = [...element.querySelectorAll('.bulk-row')].map((row) => textOf(row));
      expect(rows).toEqual(['SED-S003 · Example Supplies LLC Not known yet It is not known whether the email has gone.', 'SED-S008 · Sample Trading FZE Sent Sent']);
    });

    it('stops when the mailbox cannot send, because nothing would go, and says that the rest were not tried', async () => {
      sendEnquiry.mockReturnValue(refusal(422, 'mail.not_configured', 'The system has no mail service set up.'));
      const { element } = await open();

      await press(element, 'Send to all that are ready (2)');

      expect(sendEnquiry).toHaveBeenCalledTimes(1);
      const rows = [...element.querySelectorAll('.bulk-row')].map((row) => textOf(row));
      expect(rows[0]).toContain('Failed');
      expect(rows[1]).toContain('Not tried: the company\'s mailbox cannot send now.');
    });

    it('saves what was changed first', async () => {
      sendEnquiry.mockReturnValue(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3, SEND_OK), enquirySupplier(8, SEND_OK)] })));
      const { element } = await open();
      await type(element, 'Subject', 'Changed RFQ-26-00001');

      await press(element, 'Send to all that are ready (2)');

      expect(saveEnquiryPlan).toHaveBeenCalledTimes(1);
      expect(saveEnquiryPlan.mock.invocationCallOrder[0]).toBeLessThan(sendEnquiry.mock.invocationCallOrder[0]);
    });

    it('counts only the suppliers that can go: one that cannot, one that has gone and one asked about no line are not ready', async () => {
      enquiryPlanCall.mockReturnValue(
        of(
          enquiryPlan({
            suppliers: [
              enquirySupplier(3),
              enquirySupplier(8, { canBeSent: false, cannotBeSentBecause: 'This supplier has no email address on record.' }),
              enquirySupplier(9, SEND_OK),
              enquirySupplier(10, { lines: [enquiryLine(1, { included: false })] }),
            ],
          }),
        ),
      );
      const { element } = await open();

      expect(textOf(element)).toContain('Send to all that are ready (1)');
    });

    it('can be cleared once it is done', async () => {
      sendEnquiry.mockReturnValue(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3, SEND_OK), enquirySupplier(8, SEND_OK)] })));
      const { element } = await open();
      await press(element, 'Send to all that are ready (2)');
      expect(element.querySelectorAll('.bulk-row').length).toBe(2);

      await press(element, 'Clear');

      expect(element.querySelectorAll('.bulk-row').length).toBe(0);
    });
  });

  describe('going to the prices side by side', () => {
    it('goes to the comparison of the RFQ', async () => {
      const { element } = await open();
      const before = alerts(element);

      await press(element, 'Compare prices');

      expect(compare).toHaveBeenCalledExactlyOnceWith(RFQ);
      expect(ask).not.toHaveBeenCalled();
      expect(saveEnquiryPlan).not.toHaveBeenCalled();
      expect(alerts(element)).toEqual(before);
    });

    it('says beside the suppliers why there is nothing to compare yet', async () => {
      compare.mockResolvedValue('No supplier has given a price for RFQ-26-00001 yet. Put the prices into a supplier quotation first.');
      const { element } = await open();

      await press(element, 'Compare prices');

      expect(alerts(element).join(' ')).toContain('No supplier has given a price for RFQ-26-00001 yet.');
      expect((buttonByName(element, 'Compare prices') as HTMLButtonElement).disabled).toBe(false);
    });

    it('is not offered to a person who may not see the prices', async () => {
      mayCompare = false;
      const { element } = await open();

      expect([...element.querySelectorAll('button')].map((button) => textOf(button))).not.toContain('Compare prices');
    });

    it('is offered to a person who may only look at the enquiries', async () => {
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ canSend: false })));
      const { element } = await open();

      await press(element, 'Compare prices');

      expect(compare).toHaveBeenCalledOnce();
      expect(saveEnquiryPlan).not.toHaveBeenCalled();
    });

    it('saves what was decided here first, and stays when that was refused', async () => {
      const { element } = await open();
      await type(element, 'Subject', 'Enquiry RFQ-26-00001 for the shutdown');
      await press(element, 'Compare prices');
      expect(saveEnquiryPlan).toHaveBeenCalledOnce();
      expect(compare).toHaveBeenCalledOnce();

      saveEnquiryPlan.mockReturnValue(refusal(500, 'internal_error', 'Something went wrong on our side.'));
      await type(element, 'Subject', 'Enquiry RFQ-26-00001 for the second shutdown');
      await press(element, 'Compare prices');
      expect(compare).toHaveBeenCalledOnce();
      expect(alerts(element).join(' ')).toContain('Something went wrong on our side.');
    });

    it('asks before it leaves a window that holds anything else unsaved, and stays without a yes', async () => {
      unsaved.set(true);
      ask.mockResolvedValueOnce(false);
      const { element } = await open();

      await press(element, 'Compare prices');
      expect(ask).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ message: 'You have changes to this RFQ that are not saved. If you go to the prices now, they are lost.', tone: 'danger' }));
      expect(compare).not.toHaveBeenCalled();

      await press(element, 'Compare prices');
      expect(compare).toHaveBeenCalledOnce();
    });
  });

  describe('for everybody', () => {
    it('has nothing an accessibility check can fault: ready, with a card refused, and after sending to all', async () => {
      const { element } = await open();
      await expectNoAxeViolations(element);

      sendEnquiry.mockReturnValue(refusal(422, 'mail.delivery_failed', 'The email could not be sent.'));
      await press(element, 'Send to supplier SED-S003 · Example Supplies LLC');
      await expectNoAxeViolations(element);

      sendEnquiry.mockReturnValue(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3, SEND_OK), enquirySupplier(8, SEND_OK)] })));
      await press(element, 'Send to all that are ready (2)');
      await expectNoAxeViolations(element);
    });

    it('has nothing an accessibility check can fault: not open, only looked at, and failed to load', async () => {
      enquiryPlanCall.mockReturnValue(of(enquiryPlan({ isOpen: false, canSend: false, suppliers: [], uncovered: [] })));
      const closed = await open();
      await expectNoAxeViolations(closed.element);
      closed.fixture.destroy();
      document.body.innerHTML = '';
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: RfqsApi, useValue: { enquiryPlan: enquiryPlanCall, enquirySender: senderCall } }] });

      enquiryPlanCall.mockReturnValue(throwError(() => new ApiError(500, 'internal_error', 'Something went wrong on our side.')));
      const failed = await open();
      await expectNoAxeViolations(failed.element);
    });
  });
});
