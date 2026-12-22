import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FileDownloads } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { Subject, lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { bidApi, rfqDetail, rfqReading, submittedRfq } from '../../../../testing/rfq';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqForm } from './rfq-form';
import type { RfqDetail } from './rfq-models';
import { RfqsApi } from './rfqs-api';

const refusal = (status: number, error: unknown) => throwError(() => new HttpErrorResponse({ status, error }));

/** The RFQ once an approver has sent it back: it can be changed again, and says why it came back. */
const returned = (overrides: Partial<RfqDetail> = {}): RfqDetail =>
  rfqDetail({ status: 'returned', approverRoleName: 'Buyers', returnReason: 'The quantity of line 2 is wrong.', statusChangedByName: 'Omar Said', statusChangedAt: '2026-12-12T11:00:00Z', version: 43, ...overrides });

describe('RfqForm: submitting, approving and returning', () => {
  const update = vi.fn();
  const submit = vi.fn();
  const approve = vi.fn();
  const sendBack = vi.fn();
  const markChecked = vi.fn();
  const get = vi.fn();
  const askReason = vi.fn();
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    allowed = () => true;
    for (const mock of [update, submit, approve, sendBack, markChecked, get]) {
      mock.mockReset();
    }
    askReason.mockReset().mockResolvedValue('  The quantity of line 2 is wrong.  ');
    TestBed.configureTestingModule({
      providers: [
        {
          provide: RfqsApi,
          useValue: {
            address: () => '/api/v1/operations/rfqs',
            create: vi.fn(),
            update,
            submit,
            approve,
            sendBack,
            markChecked,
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
        { provide: ConfirmService, useValue: { ask: vi.fn(), askReason } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const hasText = (text: string) => textOf(dialog()).includes(text);
  /** The buttons of the footer, but for the menu that prints and exports the RFQ, which has its own spec (rfq-form-export.spec.ts). */
  const buttons = () =>
    [...dialog().querySelectorAll('footer button')].filter((button) => !(button.getAttribute('aria-label') ?? '').startsWith('Print or export')).map((button) => textOf(button));
  const alerts = () => [...dialog().querySelectorAll('[role="alert"] .message')].map((message) => textOf(message));
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const isOff = (button: HTMLButtonElement) => button.disabled || button.getAttribute('aria-disabled') === 'true';
  const tab = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((each) => textOf(each).startsWith(name)) as HTMLButtonElement;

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

  describe('Submit for approval', () => {
    it('is offered in the window of a draft, to a person who may change RFQs, before Cancel and Save, which stay as they are', async () => {
      await open('edit', rfqDetail());

      expect(buttons()).toEqual(['Submit for approval', 'Cancel', 'Save']);
    });

    it('is offered when the RFQ is only being looked at, and for one that was returned', async () => {
      await open('view', returned());

      expect(buttons()).toEqual(['Submit for approval', 'Edit', 'Close']);
    });

    it('is not offered in a window that makes a new RFQ: there is nothing to submit until it has been saved', async () => {
      await open('create');

      expect(buttons()).toEqual(['Cancel', 'Save']);
    });

    it('is not offered to a person who may not change RFQs, nor for an RFQ that cannot be changed', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.edit;
      await open('view', rfqDetail());
      expect(buttons()).toEqual(['Close']);

      await closeAll();
      allowed = () => true;
      await open('view', submittedRfq());
      expect(buttons()).toEqual(['Edit', 'Close']);
    });

    it('hands over an RFQ that has nothing unsaved at once, with the version it was opened at, and shows it as the server says it is now', async () => {
      submit.mockReturnValue(of(submittedRfq()));
      const { saved } = await open('view', rfqDetail());

      buttonByName(dialog(), 'Submit for approval').click();

      await vi.waitFor(() => expect(submit).toHaveBeenCalledWith(7, 41));
      expect(update).not.toHaveBeenCalled();
      await vi.waitFor(() => expect(hasText('This RFQ is waiting for approval, so it cannot be changed.')).toBe(true));
      expect(hasText('Waiting for approval by Buyers.')).toBe(true);
      expect(hasText('Submitted by Aisha Khan on 12 December 2026')).toBe(true);
      expect(toasts()).toEqual(['Submitted for approval']);
      expect(buttons()).toEqual(['Edit', 'Close']);
      // The list that opened the window loads again, while the window stays open.
      expect(saved).toHaveBeenCalledWith(expect.objectContaining({ status: 'submitted', version: 42 }));
    });

    it('turns a window that was opened for editing into one that can only be read, with every field switched off', async () => {
      submit.mockReturnValue(of(submittedRfq()));
      await open('edit', rfqDetail());

      buttonByName(dialog(), 'Submit for approval').click();

      await vi.waitFor(() => expect(buttons()).toEqual(['Save bid details', 'Close']));
      expect(field('Title').disabled).toBe(true);
      expect(hasText('This RFQ is waiting for approval, so it cannot be changed.')).toBe(true);
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
    });

    it('saves what was changed first, and submits the version that save answered with', async () => {
      update.mockReturnValue(of(rfqDetail({ title: 'Pumps and valves', version: 42 })));
      submit.mockReturnValue(of(submittedRfq({ title: 'Pumps and valves', version: 43 })));
      await open('edit', rfqDetail());
      typeInto(field('Title'), 'Pumps and valves');

      buttonByName(dialog(), 'Submit for approval').click();

      await vi.waitFor(() => expect(submit).toHaveBeenCalledWith(7, 42));
      expect(update).toHaveBeenCalledOnce();
      expect(update.mock.calls[0][0]).toBe(7);
      expect(update.mock.calls[0][1]).toMatchObject({ title: 'Pumps and valves', version: 41 });
      // One thing was done, and it is said once.
      expect(toasts()).toEqual(['Submitted for approval']);
    });

    it('does not save or submit anything while something typed is wrong, and takes the person to it', async () => {
      await open('edit', rfqDetail());
      tab('Items').click();
      typeInto(field('Title'), 'Valves');
      typeInto(field('Buyer email'), 'not an address');
      tab('Items').click();
      await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="tab"][aria-selected="true"]') as Element)).toContain('Items'));

      buttonByName(dialog(), 'Submit for approval').click();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="tab"][aria-selected="true"]') as Element)).toContain('Details'));
      expect(update).not.toHaveBeenCalled();
      expect(submit).not.toHaveBeenCalled();
      expect(hasText('Enter a valid email address.')).toBe(true);
    });

    it('does not submit when the save is refused, and says why as Save does', async () => {
      update.mockReturnValue(refusal(400, { code: 'validation_failed', errors: { title: ['The title can have at most 200 characters.'], 'lines[1].quantity': ['The quantity must be greater than zero.'] } }));
      await open('edit', rfqDetail());
      typeInto(field('Title'), 'Valves');

      buttonByName(dialog(), 'Submit for approval').click();

      await vi.waitFor(() => expect(alerts()).toContain('Line 2: The quantity must be greater than zero.'));
      expect(hasText('The title can have at most 200 characters.')).toBe(true);
      expect(submit).not.toHaveBeenCalled();
      expect(tab('Items').hasAttribute('data-error')).toBe(true);
    });

    it('saves, but does not submit, when the saved RFQ still has something missing: what is missing is listed', async () => {
      update.mockReturnValue(of(rfqDetail({ version: 42, submitProblems: ['Line 2 has no unit of measure. Choose one.'] })));
      await open('edit', rfqDetail());
      typeInto(field('Title'), 'Valves');

      buttonByName(dialog(), 'Submit for approval').click();

      await vi.waitFor(() => expect(hasText('Before you can submit')).toBe(true));
      expect(hasText('Line 2 has no unit of measure. Choose one.')).toBe(true);
      expect(submit).not.toHaveBeenCalled();
      expect(toasts()).toEqual(['RFQ saved. Put right what is listed, then submit it.']);
    });

    describe('what is missing', () => {
      const MISSING = ['Line 2 has no unit of measure. Choose one.', 'Line 3 has no item. Choose one, or ask for a new one.'];

      it('is listed above the tabs, and the button waits until nothing is', async () => {
        await open('view', rfqDetail({ submitProblems: MISSING }));

        expect(hasText('Before you can submit')).toBe(true);
        expect([...dialog().querySelectorAll('.problems li')].map((item) => textOf(item))).toEqual(MISSING);
        expect(isOff(buttonByName(dialog(), 'Submit for approval'))).toBe(true);
      });

      it('is not listed when nothing is missing, nor for an RFQ that cannot be changed', async () => {
        await open('view', rfqDetail());
        expect(hasText('Before you can submit')).toBe(false);

        await closeAll();
        await open('view', submittedRfq({ submitProblems: MISSING }));
        expect(hasText('Before you can submit')).toBe(false);
      });

      it('does not make the button wait once something has been changed and not saved, which may be what puts it right', async () => {
        await open('edit', rfqDetail({ submitProblems: MISSING }));
        expect(isOff(buttonByName(dialog(), 'Submit for approval'))).toBe(true);

        typeInto(field('Title'), 'Valves');

        await vi.waitFor(() => expect(isOff(buttonByName(dialog(), 'Submit for approval'))).toBe(false));
      });

      it('is what the server says when it refuses the submit (rfq.not_ready), and nothing is said twice', async () => {
        submit.mockReturnValue(refusal(400, { code: 'rfq.not_ready', detail: 'The RFQ cannot be submitted yet. Line 2 has no unit of measure.', errors: { rfq: ['Line 2 has no unit of measure. Choose one.'] } }));
        await open('view', rfqDetail());

        buttonByName(dialog(), 'Submit for approval').click();

        await vi.waitFor(() => expect(hasText('Before you can submit')).toBe(true));
        expect([...dialog().querySelectorAll('.problems li')].map((item) => textOf(item))).toEqual(['Line 2 has no unit of measure. Choose one.']);
        expect(alerts()).toEqual([]);
        expect(isOff(buttonByName(dialog(), 'Submit for approval'))).toBe(true);
      });
    });

    it('says what to do when nobody has been chosen to approve RFQs', async () => {
      submit.mockReturnValue(refusal(409, { code: 'rfq.no_approver', detail: 'No role has been chosen to approve RFQs yet.' }));
      await open('view', rfqDetail());

      buttonByName(dialog(), 'Submit for approval').click();

      await vi.waitFor(() => expect(alerts()).toEqual(['No role has been chosen to approve RFQs. Ask an administrator to choose one in Operations, RFQ Settings.']));
      expect(toasts()).toEqual([]);
    });

    it('says somebody else changed the RFQ, and shows it as it is now', async () => {
      submit.mockReturnValue(refusal(409, { code: 'conflict.stale_record', detail: 'The record was changed by someone else.' }));
      get.mockReturnValue(of(rfqDetail({ title: 'Changed by somebody else', version: 44 })));
      await open('view', rfqDetail());

      buttonByName(dialog(), 'Submit for approval').click();

      await vi.waitFor(() => expect(alerts()).toEqual(['Somebody else changed this RFQ after you opened it. It is shown as it is now.']));
      expect(get).toHaveBeenCalledWith(7);
      expect(hasText('Changed by somebody else')).toBe(true);
    });

    it('is busy while it works: it cannot be pressed again, and the window cannot be closed', async () => {
      const answer = new Subject<RfqDetail>();
      submit.mockReturnValue(answer);
      const { ref } = await open('view', rfqDetail());

      buttonByName(dialog(), 'Submit for approval').click();
      await vi.waitFor(() => expect(submit).toHaveBeenCalledOnce());
      buttonByName(dialog(), 'Submit for approval').click();
      buttonByName(dialog(), 'Close').click();

      expect(submit).toHaveBeenCalledOnce();
      expect(document.querySelector('[role="dialog"]')).not.toBeNull();
      answer.next(submittedRfq());
      answer.complete();
      await vi.waitFor(() => expect(hasText('Waiting for approval by Buyers.')).toBe(true));
      expect(await ref.requestClose()).toBe(true);
    });
  });

  describe('Approve and Return', () => {
    const waiting = () => submittedRfq({ canApprove: true });

    it('are offered to a person in the role that approves it, in a window that reads it, before Close', async () => {
      await open('view', waiting());

      expect(buttons()).toEqual(['Return', 'Approve', 'Edit', 'Close']);
    });

    it('are offered in a window that was asked for editing too: it reads the RFQ, and has them beside Close', async () => {
      await open('edit', waiting());

      expect(buttons()).toEqual(['Return', 'Approve', 'Save bid details', 'Close']);
    });

    it('are offered to a person who may only see RFQs: the role decides, not a permission', async () => {
      allowed = (code) => code === OPERATIONS_PERMISSIONS.rfq.view;
      await open('view', waiting());

      expect(buttons()).toEqual(['Return', 'Approve', 'Close']);
    });

    it('are not offered to anybody else, whatever else they may do, nor for an RFQ that is not waiting', async () => {
      await open('view', submittedRfq({ canApprove: false }));
      expect(buttons()).toEqual(['Edit', 'Close']);

      await closeAll();
      await open('view', rfqDetail({ canApprove: true }));
      expect(() => buttonByName(dialog(), 'Approve')).toThrow();
    });

    it('approve it: what the server answers is what the window shows, and the list loads again', async () => {
      approve.mockReturnValue(of(rfqDetail({ status: 'approved', isChangeable: false, approverRoleName: 'Buyers', statusChangedByName: 'Omar Said', statusChangedAt: '2026-12-12T11:00:00Z', version: 43 })));
      const { saved } = await open('view', waiting());

      buttonByName(dialog(), 'Approve').click();

      await vi.waitFor(() => expect(approve).toHaveBeenCalledWith(7));
      await vi.waitFor(() => expect(buttons()).toEqual(['Edit', 'Close']));
      expect(hasText('Approved by Omar Said on 12 December 2026')).toBe(true);
      expect(hasText('This RFQ is approved, so it cannot be changed.')).toBe(true);
      expect(toasts()).toEqual(['RFQ approved']);
      expect(saved).toHaveBeenCalledWith(expect.objectContaining({ status: 'approved' }));
    });

    it('send it back: the person is asked why, and the reason is sent as it was written, without the spaces round it', async () => {
      sendBack.mockReturnValue(of(returned()));
      await open('view', waiting());

      buttonByName(dialog(), 'Return').click();

      await vi.waitFor(() => expect(sendBack).toHaveBeenCalledWith(7, 'The quantity of line 2 is wrong.'));
      expect(askReason).toHaveBeenCalledWith(expect.objectContaining({ title: 'Return this RFQ?', label: 'Why is it going back?', confirmLabel: 'Return', maxLength: 500 }));
      expect(toasts()).toEqual(['RFQ returned']);
    });

    it('once it is sent back the window says by whom and why, and it can be changed again: the way to Edit and to submit it is there', async () => {
      sendBack.mockReturnValue(of(returned()));
      await open('view', waiting());

      buttonByName(dialog(), 'Return').click();

      await vi.waitFor(() => expect(hasText('Returned by Omar Said')).toBe(true));
      expect(hasText('The quantity of line 2 is wrong.')).toBe(true);
      expect(hasText('so it cannot be changed')).toBe(false);
      expect(buttons()).toEqual(['Submit for approval', 'Edit', 'Close']);
    });

    it('send nothing when the person does not say why', async () => {
      askReason.mockResolvedValue(null);
      await open('view', waiting());

      buttonByName(dialog(), 'Return').click();

      await vi.waitFor(() => expect(askReason).toHaveBeenCalled());
      expect(sendBack).not.toHaveBeenCalled();
      expect(toasts()).toEqual([]);
    });

    it('are refused to a person who is not in the role, in words, whatever the window showed', async () => {
      approve.mockReturnValue(refusal(403, { code: 'rfq.not_an_approver', detail: 'Only people in the role that approves RFQs can approve or return this RFQ.' }));
      await open('view', waiting());

      buttonByName(dialog(), 'Approve').click();

      await vi.waitFor(() => expect(alerts()).toEqual(['Only people in the role that approves RFQs can approve or return this RFQ.']));
      expect(toasts()).toEqual([]);
    });

    it('are refused when somebody else decided first, and the window shows what they decided', async () => {
      approve.mockReturnValue(refusal(409, { code: 'rfq.not_waiting_for_approval', detail: 'This RFQ is not waiting for approval any more.' }));
      get.mockReturnValue(of(rfqDetail({ status: 'approved', isChangeable: false, statusChangedByName: 'Omar Said', statusChangedAt: '2026-12-12T11:00:00Z', version: 43 })));
      await open('view', waiting());

      buttonByName(dialog(), 'Approve').click();

      await vi.waitFor(() => expect(alerts()).toEqual(['This RFQ is not waiting for approval any more.']));
      await vi.waitFor(() => expect(hasText('Approved by Omar Said')).toBe(true));
      expect(buttons()).toEqual(['Edit', 'Close']);
    });
  });

  describe('where it stands', () => {
    const facts = () => textOf(dialog().querySelector('erp-description-list') as Element);

    it('is said for an RFQ that is waiting, with the role it waits for and who submitted it', async () => {
      await open('view', submittedRfq());

      expect(facts()).toContain('Waiting for approval by Buyers.');
      expect(facts()).toContain('Submitted by Aisha Khan');
    });

    it('is said for one that was sent back, with the reason', async () => {
      await open('view', returned());

      expect(facts()).toContain('Returned by Omar Said');
      expect(facts()).toContain('The quantity of line 2 is wrong.');
    });

    it('is said for one that was approved', async () => {
      await open('view', rfqDetail({ status: 'approved', isChangeable: false, statusChangedByName: 'Omar Said', statusChangedAt: '2026-12-12T11:00:00Z' }));

      expect(facts()).toContain('Approved by Omar Said on 12 December 2026');
    });

    it('is not said for a draft', async () => {
      await open('view', rfqDetail());

      expect(facts()).not.toContain('Approval');
    });
  });

  describe('how the files were read', () => {
    it('is told above the tabs for an RFQ that was made from files, with what is to be checked and what was done', async () => {
      await open('edit', rfqDetail({ import: rfqReading(), submitProblems: ['Check what the reading of the customer\'s files asked you to look at.'] }));

      const panel = textOf(dialog().querySelector('erp-rfq-import-panel') as Element);
      expect(panel).toContain('How the files were read');
      expect(panel).toContain('To check');
      expect(panel).toContain('Line 2 has no unit. Choose one.');
      expect(panel).toContain('Done for you (1)');
    });

    it('is not told for an RFQ that was typed', async () => {
      await open('edit', rfqDetail());

      expect(dialog().querySelector('erp-rfq-import-panel')).toBeNull();
    });

    it('says the layout is not known, for files nobody could read, and that the lines are to be entered by hand', async () => {
      await open('edit', rfqDetail({ lines: [], import: rfqReading({ status: 'unreadable', needsCheck: false, warnings: [], reader: null }) }));

      expect(hasText('The system does not know this layout yet. The files are attached; enter the lines by hand.')).toBe(true);
    });

    it('says the person looked, and takes what is missing from the server afterwards: the submit that was waiting for the check does not wait for it any more', async () => {
      markChecked.mockReturnValue(of(rfqReading({ needsCheck: false, isChecked: true })));
      get.mockReturnValue(of(rfqDetail({ import: rfqReading({ needsCheck: false, isChecked: true }), submitProblems: [] })));
      await open('edit', rfqDetail({ import: rfqReading(), submitProblems: ["Look at what the reading of the customer's files asked you to look at, then say you have."] }));
      expect(isOff(buttonByName(dialog(), 'Submit for approval'))).toBe(true);

      buttonByName(dialog(), 'I have checked this').click();

      await vi.waitFor(() => expect(markChecked).toHaveBeenCalledWith(5));
      await vi.waitFor(() => expect(textOf(dialog().querySelector('erp-rfq-import-panel') as Element)).toContain('Checked'));
      expect(get).toHaveBeenCalledWith(7);
      expect(() => buttonByName(dialog(), 'I have checked this')).toThrow();
      expect(hasText('Before you can submit')).toBe(false);
      expect(isOff(buttonByName(dialog(), 'Submit for approval'))).toBe(false);
    });

    it('keeps what the person typed when it asks for what is missing again: only what the check changed is taken', async () => {
      markChecked.mockReturnValue(of(rfqReading({ needsCheck: false, isChecked: true })));
      get.mockReturnValue(of(rfqDetail({ title: 'Somebody else typed this', import: rfqReading({ needsCheck: false, isChecked: true }) })));
      await open('edit', rfqDetail({ import: rfqReading() }));
      typeInto(field('Title'), 'What I typed');

      buttonByName(dialog(), 'I have checked this').click();
      await vi.waitFor(() => expect(textOf(dialog().querySelector('erp-rfq-import-panel') as Element)).toContain('Checked'));

      expect(field('Title').value).toBe('What I typed');
    });

    it('is not asked of a person who may not change RFQs', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.edit;
      await open('view', rfqDetail({ import: rfqReading() }));

      expect(() => buttonByName(dialog(), 'I have checked this')).toThrow();
      expect(hasText('Line 2 has no unit. Choose one.')).toBe(true);
    });

    it('says why when it cannot say they looked', async () => {
      markChecked.mockReturnValue(refusal(404, { code: 'rfq_import.not_found', detail: 'The reading was not found.' }));
      await open('edit', rfqDetail({ import: rfqReading() }));

      buttonByName(dialog(), 'I have checked this').click();

      await vi.waitFor(() => expect(alerts()).toEqual(['The reading was not found.']));
    });
  });

  it('has no accessibility violations with the files read, what is missing and the actions in view', async () => {
    await open('edit', rfqDetail({ import: rfqReading(), submitProblems: ['Line 2 has no unit of measure. Choose one.'] }));

    await expectNoAxeViolations(dialog());
  });

  it('has none when it waits for approval, with its actions', async () => {
    await open('view', submittedRfq({ canApprove: true }));

    await expectNoAxeViolations(dialog());
  });

  it('closes for good with Close, and leaves nothing open', async () => {
    const { ref } = await open('view', submittedRfq({ canApprove: true }));

    buttonByName(dialog(), 'Close').click();

    expect(await lastValueFrom(ref.closed, { defaultValue: undefined })).toBeUndefined();
  });
});
