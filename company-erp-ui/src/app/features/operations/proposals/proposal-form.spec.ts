import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ApiError, FileDownloads } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto, wordsOf } from '../../../../testing/dom';
import {
  PROPOSAL_NUMBER,
  proposalDetail,
  proposalFigures,
  proposalFile,
  proposalMail,
  proposalNote,
  proposalVersion,
  returnedVersion,
  revisedProposal,
  sentFile,
  sentProposal,
  sentVersion,
  unpricedFigures,
} from '../../../../testing/proposal';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { ProposalForm } from './proposal-form';
import type { ProposalDetail, ProposalInput } from './proposal-models';
import { ProposalsApi } from './proposals-api';

const RIGHTS = OPERATIONS_PERMISSIONS.proposal;
const refusal = (status: number, code: string, message: string, errors: Record<string, string[]> = {}) => throwError(() => new ApiError(status, code, message, errors));

/** What the ordinary draft sends when nobody has changed anything. */
const INPUT: ProposalInput = {
  validityDays: 30,
  vatPercent: 5,
  paymentTerms: '30 days from invoice',
  deliveryTerms: 'DDU',
  contactName: 'Mary Example',
  recipient: 'buyer@example.test',
  cc: [],
  subject: `Proposal ${PROPOSAL_NUMBER} for 6000158172`,
  body: 'Dear Mary Example,\n\nPlease find our proposal attached.',
  words: [],
  terms: [
    { title: 'Warranty', body: 'Twelve months.' },
    { title: 'Returns', body: 'Within 14 days.' },
  ],
};

describe('ProposalForm', () => {
  const api = {
    get: vi.fn<ProposalsApi['get']>(),
    preview: vi.fn<ProposalsApi['preview']>(),
    document: vi.fn<ProposalsApi['document']>(),
    update: vi.fn<ProposalsApi['update']>(),
    send: vi.fn<ProposalsApi['send']>(),
    markSent: vi.fn<ProposalsApi['markSent']>(),
    addRevision: vi.fn<ProposalsApi['addRevision']>(),
    removeRevision: vi.fn<ProposalsApi['removeRevision']>(),
    finalise: vi.fn<ProposalsApi['finalise']>(),
    notAccept: vi.fn<ProposalsApi['notAccept']>(),
    reopen: vi.fn<ProposalsApi['reopen']>(),
    upload: vi.fn<ProposalsApi['upload']>(),
    addFile: vi.fn<ProposalsApi['addFile']>(),
    removeFile: vi.fn<ProposalsApi['removeFile']>(),
    fileUrl: (id: number, fileId: number) => `/files/${id}/${fileId}`,
  };
  const downloads = { save: vi.fn<FileDownloads['save']>(), view: vi.fn<FileDownloads['view']>(), show: vi.fn<FileDownloads['show']>(), keep: vi.fn<FileDownloads['keep']>() };
  const ask = vi.fn<ConfirmService['ask']>();
  const askReason = vi.fn<ConfirmService['askReason']>();
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    for (const mock of [...Object.values(api), ...Object.values(downloads)]) {
      if (vi.isMockFunction(mock)) {
        mock.mockReset();
      }
    }
    api.preview.mockReturnValue(of(proposalFigures({ stamp: 'stamp-2' })));
    downloads.view.mockResolvedValue('opened');
    downloads.show.mockReturnValue('opened');
    ask.mockReset().mockResolvedValue(true);
    askReason.mockReset().mockResolvedValue('  A longer validity.  ');
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ProposalsApi, useValue: api },
        { provide: FileDownloads, useValue: downloads },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask, askReason } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  async function settle() {
    for (let round = 0; round < 12; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  /** The proposal's window, which is under any other that it opens. */
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  /** The window on top. */
  const top = () => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')].at(-1) as HTMLElement;
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const alerts = () => [...dialog().querySelectorAll('erp-alert')].map((alert) => wordsOf(alert));
  const ACTIONS = ['Preview', 'Document', 'Mark as sent another way', 'Send', 'Send again', 'New revision', 'Not accepted', 'Finalise', 'Reopen', 'Cancel', 'Save', 'Edit', 'Close', 'Remove'];
  const footer = () => [...dialog().querySelectorAll('button')].map((button) => textOf(button)).filter((name) => ACTIONS.includes(name));
  const press = async (name: string, root: () => HTMLElement = dialog) => {
    buttonByName(root(), name).click();
    await settle();
  };
  const field = (label: string, root: ParentNode = dialog()) => fieldByLabel(root, label) as HTMLInputElement;
  const type = async (label: string, text: string, root?: ParentNode) => {
    typeInto(field(label, root), text);
    await settle();
  };
  const tabNamed = (name: string) => [...dialog().querySelectorAll<HTMLElement>('[role="tab"]')].find((tab) => textOf(tab).startsWith(name)) as HTMLElement;
  const shownTab = () => textOf(dialog().querySelector('[role="tab"][aria-selected="true"]') as HTMLElement);
  const choose = async (menu: string, entry: string) => {
    buttonByName(dialog(), menu).click();
    await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menuitem"]')).not.toBeNull());
    ([...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((each) => textOf(each).includes(entry)) as HTMLElement).click();
    await settle();
  };
  const otherWindow = () => vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]')).toHaveLength(2));

  async function open(record: ProposalDetail = proposalDetail(), mode: 'edit' | 'view' = 'edit') {
    const ref = TestBed.inject(ModalService).open<ProposalForm, ProposalDetail, RecordModalData<ProposalDetail>>(ProposalForm, {
      title: 'Proposal',
      mode,
      size: 'fullscreen',
      data: { id: record.id, record },
    });
    await vi.waitFor(() => expect(dialog()?.querySelector('erp-proposal-items')).toBeInstanceOf(HTMLElement));
    await settle();
    const saved = vi.fn();
    const closed = vi.fn();
    ref.saved.subscribe(saved);
    ref.closed.subscribe(closed);
    return { ref, saved, closed };
  }

  describe('looked at', () => {
    it('says what it is, what is offered, on what terms and in which words, and has nothing to change', async () => {
      await open(proposalDetail(), 'view');

      const words = wordsOf(dialog());
      for (const said of [
        'Title Gaskets, valves and bolts', 'Customer SED-C001 · Example Gas Operations', "Customer's RFQ number 6000158172", 'It has not been sent to the customer yet.', 'Total without VAT USD', '2,940.30', 'VAT 5%', '147.02',
        '3,087.32', 'Customer line 10 · Material 700123', '14 days', 'The prices are those of the approved cost sheet.', 'Mary Example', '30 days from invoice', 'DDU', '1. Warranty Twelve months.', 'buyer@example.test',
      ]) {
        expect(words).toContain(said);
      }
      expect(dialog().querySelector('input:not([type="file"])')).toBeNull();
      expect(footer()).toEqual(['Preview', 'Mark as sent another way', 'Send', 'Edit', 'Close']);
      await expectNoAxeViolations(dialog());
    });

    it('has five tabs, and shows the way it came, from the RFQ on', async () => {
      await open(proposalDetail(), 'view');

      expect([...dialog().querySelectorAll('[role="tab"]')].map((tab) => textOf(tab))).toEqual(['Items', 'Terms', 'Message', 'Mails', 'Files']);
      const steps = [...dialog().querySelectorAll('ol[aria-label="From the RFQ on"] > li')];
      expect(steps.map((step) => step.querySelector('a')?.getAttribute('href'))).toEqual(['/operations/rfqs?view=7', '/operations/price-comparisons?view=5', '/operations/cost-sheets?view=9', undefined]);
    });

    it('shows the mails of the customer and the files, in the words of a customer', async () => {
      const files = [sentFile(21, 'pdf'), proposalFile(30, { fileName: 'order.pdf', kind: 'person' })];
      await open(sentProposal({ files, mails: [proposalMail(1, { senderIsUnknown: true })], repliedAt: '2026-12-24T07:30:00+00:00' }), 'view');

      expect(wordsOf(dialog())).toContain('Can it be valid for 60 days?');
      expect(wordsOf(dialog())).toContain('not on record for the customer');
      expect(wordsOf(dialog())).toContain('Customer replied');
      expect(wordsOf(dialog())).toContain('order.pdf');
      expect(tabNamed('Mails').textContent).toContain('1');
    });

    it('offers only what the person may do', async () => {
      allowed = (code) => code === RIGHTS.view;
      const { ref } = await open(proposalDetail(), 'view');
      expect(footer()).toEqual(['Preview', 'Close']);
      ref.close();

      await vi.waitFor(() => expect(dialog()).toBeNull());
      await open(sentProposal({ files: [proposalFile(30)] }), 'view');
      expect(footer()).toEqual(['Document', 'Close']);
      expect(wordsOf(dialog())).not.toContain('Add a file');
    });

    it('is sent as it is saved by somebody who may send and not change it', async () => {
      allowed = (code) => code === RIGHTS.view || code === RIGHTS.send;
      api.send.mockReturnValue(of(sentProposal()));
      await open(proposalDetail(), 'view');

      await press('Send');

      expect(api.send).toHaveBeenCalledExactlyOnceWith(3, { ...INPUT, version: 51, stamp: 'stamp-1', acknowledgeWarnings: false });
      expect(footer()).toEqual(['Document', 'Close']);
    });
  });

  describe('changed', () => {
    it('is worked out by the server a moment later, saved as a whole, and closes', async () => {
      api.update.mockReturnValue(of(proposalDetail({ version: 52 })));
      const { closed } = await open();
      await expectNoAxeViolations(dialog());

      await type('VAT (%)', '');
      await type('Valid for (days)', '60');
      await vi.waitFor(() => expect(api.preview).toHaveBeenCalled());
      expect(api.preview).toHaveBeenLastCalledWith(3, { ...INPUT, vatPercent: null, validityDays: 60, recipient: null });
      await press('Save');

      expect(api.update).toHaveBeenCalledExactlyOnceWith(3, { ...INPUT, vatPercent: null, validityDays: 60, version: 51 });
      await vi.waitFor(() => expect(closed).toHaveBeenCalledOnce());
      expect(toasts()).toContain(`${PROPOSAL_NUMBER} saved.`);
    });

    it('sends nothing when nothing was changed', async () => {
      const { closed } = await open();

      await press('Save');

      await vi.waitFor(() => expect(closed).toHaveBeenCalledOnce());
      expect(api.update).not.toHaveBeenCalled();
    });

    it('takes the person to the tab with something wrong on it, and sends nothing', async () => {
      await open();

      await type('Copies to', 'sales@example.test, nobody');
      await press('Save');

      await vi.waitFor(() => expect(shownTab()).toContain('Message'));
      expect(wordsOf(dialog())).toContain('"nobody" is not an email address.');
      expect(api.update).not.toHaveBeenCalled();
    });

    it('puts an item in other words, and says which was changed', async () => {
      await open();

      await press('Change how item 1 reads');
      await otherWindow();
      expect(wordsOf(top())).toContain('Unit price USD 15.73');
      await type('Make', '', top());
      await type('Delivery time (days)', '21', top());
      expect(wordsOf(top())).toContain('It was: Flexa');
      await expectNoAxeViolations(top());
      await press('Put in the table', top);

      await vi.waitFor(() => expect(api.preview).toHaveBeenCalled());
      expect(api.preview.mock.calls.at(-1)?.[1].words).toEqual([
        { key: 'rfq-101', field: 'manufacturer', value: null, instead: 'Flexa' },
        { key: 'rfq-101', field: 'delivery_days', value: '21', instead: '14' },
      ]);
    });

    it('says a refusal about an item at the top, and one about a field beside it', async () => {
      api.update.mockReturnValue(refusal(400, 'validation.failed', 'Not valid.', { subject: ['The subject is too long.'] }));
      await open();

      await type('Payment terms', 'Net 60');
      await press('Save');

      await vi.waitFor(() => expect(shownTab()).toContain('Message'));
      expect(wordsOf(dialog())).toContain('The subject is too long.');
    });

    it('says what cannot be worked out, and tries again', async () => {
      api.preview.mockReturnValueOnce(refusal(503, 'service.unavailable', 'The service is not available.'));
      await open();

      await type('VAT (%)', '7');
      await vi.waitFor(() => expect(alerts().join()).toContain('The figures could not be worked out'));
      await press('Try again');

      await vi.waitFor(() => expect(alerts().join()).not.toContain('The figures could not be worked out'));
    });
  });

  describe('its document', () => {
    it('is a draft made of what is on screen until it is sent: a PDF in a tab of its own, an Excel file saved', async () => {
      const blob = new Blob(['x']);
      api.document.mockResolvedValue({ blob, fileName: 'PRP-26-00001 draft.pdf' });
      await open();

      await choose('Preview as a file', 'PDF');
      await vi.waitFor(() => expect(downloads.show).toHaveBeenCalledExactlyOnceWith(blob, 'PRP-26-00001 draft.pdf'));
      expect(api.document).toHaveBeenLastCalledWith(3, 'pdf', INPUT);

      await choose('Preview as a file', 'Excel');
      await vi.waitFor(() => expect(downloads.keep).toHaveBeenCalledOnce());
      expect(toasts().join()).toContain('was saved as');
    });

    it('is the very file the customer got once it is sent, the last one when there are several', async () => {
      downloads.view.mockResolvedValue('saved');
      await open(sentProposal({ files: [sentFile(21, 'pdf'), sentFile(22, 'xlsx'), sentFile(25, 'pdf')] }), 'view');

      await choose('Document as a file', 'PDF');

      expect(downloads.view).toHaveBeenCalledExactlyOnceWith('/files/3/25', `${PROPOSAL_NUMBER}.pdf`);
      expect(api.document).not.toHaveBeenCalled();
      expect(toasts().join()).toContain('did not open a new tab');
    });

    it('is not made while something has to be put right first', async () => {
      await open(proposalDetail({ shown: proposalVersion({ figures: unpricedFigures() }), chain: [] }));
      api.preview.mockReturnValue(of(unpricedFigures()));

      await choose('Preview as a file', 'PDF');

      expect(api.document).not.toHaveBeenCalled();
      expect(alerts().join()).toContain('The cost sheet is not approved.');
    });
  });

  describe('sent', () => {
    it('goes out after a yes that says to whom, with the prices the person was looking at', async () => {
      api.send.mockReturnValue(of(sentProposal()));
      const { saved } = await open();

      await type('Copies to', 'sales@example.test; Sales@example.test');
      await press('Send');

      expect(ask).toHaveBeenCalledOnce();
      expect(ask.mock.calls[0][0]).toMatchObject({ title: `Send ${PROPOSAL_NUMBER} to the customer?`, confirmLabel: 'Send', points: [] });
      expect(ask.mock.calls[0][0].message).toContain('buyer@example.test, sales@example.test');
      expect(api.send).toHaveBeenCalledExactlyOnceWith(3, { ...INPUT, cc: ['sales@example.test'], version: 51, stamp: 'stamp-1', acknowledgeWarnings: false });
      expect(saved).toHaveBeenCalled();
      expect(toasts()).toContain(`${PROPOSAL_NUMBER} is sent to the customer.`);
      expect(footer()).toEqual(['Document', 'New revision', 'Not accepted', 'Finalise', 'Close']);
      expect(alerts().join()).toContain('Choose New revision to change it.');
    });

    it('does not go without a yes', async () => {
      ask.mockResolvedValue(false);
      await open();

      await press('Send');

      expect(api.send).not.toHaveBeenCalled();
    });

    it('asks first for what the mail needs, on the tab where it is entered', async () => {
      await open(proposalDetail({ shown: proposalVersion({ recipient: null, subject: 'Our offer' }) }));

      await press('Send');

      await vi.waitFor(() => expect(shownTab()).toContain('Message'));
      expect(wordsOf(dialog())).toContain('Enter the address the proposal goes to.');
      expect(wordsOf(dialog())).toContain(`The subject must contain the proposal number ${PROPOSAL_NUMBER}`);
      expect(ask).not.toHaveBeenCalled();
    });

    it('still marks it as sent when only the mail had something missing', async () => {
      await open(proposalDetail({ shown: proposalVersion({ recipient: null }) }));
      await press('Send');
      expect(wordsOf(dialog())).toContain('Enter the address the proposal goes to.');

      await press('Mark as sent another way');

      await otherWindow();
      expect(field('How is it sent?', top())).toBeInstanceOf(HTMLInputElement);
    });

    it('has the person read what is doubtful, and tells the server that they have', async () => {
      const warning = 'The message names the supplier Sample Trading FZE.';
      api.send.mockReturnValue(of(sentProposal()));
      await open(proposalDetail({ shown: proposalVersion({ figures: proposalFigures({ warnings: [proposalNote('names_supplier', warning)] }) }) }));
      expect(alerts().join()).toContain(warning);

      await press('Send');

      expect(ask.mock.calls[0][0]).toMatchObject({ points: [warning], confirmLabel: 'Send as it is' });
      expect(api.send.mock.calls[0][1].acknowledgeWarnings).toBe(true);
    });

    it('asks once more when the server points out something new', async () => {
      api.send.mockReturnValueOnce(refusal(409, 'proposal.needs_acknowledgement', 'The subject names a supplier.')).mockReturnValueOnce(of(sentProposal()));
      await open();

      await press('Send');

      expect(ask.mock.calls[1][0].message).toBe('The subject names a supplier.');
      expect(api.send.mock.calls.map(([, input]) => input.acknowledgeWarnings)).toEqual([false, true]);
    });

    it('does not go when the prices have changed: the new ones are shown', async () => {
      api.send.mockReturnValue(refusal(409, 'proposal.prices_changed', 'The prices have changed since you looked.'));
      api.preview.mockReturnValue(of(proposalFigures({ total: 5000, stamp: 'stamp-9' })));
      await open();

      await press('Send');

      await vi.waitFor(() => expect(wordsOf(dialog())).toContain('5,000.00'));
      expect(alerts().join()).toContain('The prices have changed since you looked.');
    });

    it('says once why the mail did not go, and shows the proposal as it is saved by then', async () => {
      const failed = proposalVersion({ sending: 'failed', attempts: 1, lastError: 'The mail service refused it.' });
      api.send.mockReturnValue(refusal(422, 'mail.delivery_failed', 'The mail service refused it.'));
      api.get.mockReturnValue(of(proposalDetail({ shown: failed, version: 53 })));
      await open();

      await press('Send');

      await vi.waitFor(() => expect(alerts().filter((words) => words.includes('The mail service refused it.'))).toHaveLength(1));
      expect(footer()).toContain('Send');
    });

    it('does not call it failed when nobody knows whether it went', async () => {
      const onItsWay = sentVersion({ sending: 'sending', sentAt: null, canBeSent: true });
      api.send.mockReturnValue(refusal(502, 'mail.no_answer', 'The mail service has not answered.'));
      api.get.mockReturnValue(of(proposalDetail({ status: 'draft', shown: onItsWay })));
      await open();

      await press('Send');

      await vi.waitFor(() => expect(wordsOf(dialog())).toContain('On its way'));
      expect(alerts().join()).toContain('The mail service has not answered.');
      expect(footer()).toEqual(['Document', 'Send again', 'Close']);
    });

    it('is sent again after it came back, with another address and everything else as it was', async () => {
      api.send.mockReturnValue(of(sentProposal()));
      await open(sentProposal({ shown: returnedVersion() }));
      expect(alerts().join()).toContain('It came back from at least one of the addresses.');
      expect(dialog().querySelector('erp-proposal-items erp-icon-button')).toBeNull();

      await type('To', 'office@example.test');
      await press('Send again');

      expect(api.send).toHaveBeenCalledExactlyOnceWith(3, { ...INPUT, recipient: 'office@example.test', words: null, terms: null, version: 52, stamp: '', acknowledgeWarnings: false });
      expect(api.preview).not.toHaveBeenCalled();
    });

    it('is marked as sent another way, with how', async () => {
      api.markSent.mockReturnValue(of(sentProposal({ shown: sentVersion({ sending: 'another_way', sentWay: 'SAP Ariba' }) })));
      await open(proposalDetail({ shown: proposalVersion({ recipient: null }) }));

      await press('Mark as sent another way');
      await otherWindow();
      expect(wordsOf(top())).toContain('No mail goes out.');
      await press('Mark as sent', top);
      expect(field('How is it sent?', top()).getAttribute('aria-invalid')).toBe('true');
      await type('How is it sent?', ' SAP Ariba ', top());
      await press('Mark as sent', top);

      await vi.waitFor(() => expect(api.markSent).toHaveBeenCalledOnce());
      expect(api.markSent.mock.calls[0][1]).toMatchObject({ way: 'SAP Ariba', recipient: null, stamp: 'stamp-1', version: 51 });
      await settle();
      expect(wordsOf(dialog())).toContain('Sent through SAP Ariba, as Ada Lovelace said');
    });
  });

  describe('the next round', () => {
    it('begins with what the customer asked for, and is opened for changing', async () => {
      api.addRevision.mockReturnValue(of(revisedProposal()));
      await open(sentProposal());

      await press('New revision');

      expect(askReason.mock.calls[0][0]).toMatchObject({ title: `Make Revision 1 of ${PROPOSAL_NUMBER}?`, label: 'What did the customer ask for?' });
      expect(api.addRevision).toHaveBeenCalledExactlyOnceWith(3, 52, 'A longer validity.');
      expect(wordsOf(dialog())).toContain('The customer asked for: A longer validity.');
      expect(field('Valid for (days)').readOnly).toBe(false);
      expect(footer()).toEqual(['Remove', 'Preview', 'Mark as sent another way', 'Send', 'Cancel', 'Save']);
    });

    it('is opened again for changing from a window that was only looked at', async () => {
      api.addRevision.mockReturnValue(of(revisedProposal()));
      const { closed, saved } = await open(sentProposal(), 'view');

      await press('New revision');

      expect(saved).toHaveBeenCalled();
      expect(closed).toHaveBeenCalledOnce();
    });

    it('says how to come to other prices while the cost sheet is not approved', async () => {
      await open(revisedProposal({ shown: proposalVersion({ number: 1, figures: unpricedFigures() }) }));

      expect(alerts().join()).toContain('For other items, quantities or suppliers, begin with the price comparison');
    });

    it('is taken away again after a yes, while it has gone nowhere', async () => {
      api.removeRevision.mockReturnValue(of(sentProposal()));
      await open(revisedProposal());

      await press('Remove Revision 1');

      expect(ask.mock.calls[0][0].message).toContain('the original is the latest again');
      expect(api.removeRevision).toHaveBeenCalledExactlyOnceWith(3, 1, 60);
      expect(toasts()).toContain('Revision 1 is removed.');
    });

    it('leaves the versions before to be looked at, after a question when something is not saved', async () => {
      api.get.mockReturnValue(of(revisedProposal({ shown: sentVersion() })));
      ask.mockResolvedValueOnce(false).mockResolvedValueOnce(true);
      await open(revisedProposal());
      await type('Payment terms', 'Net 60');
      const pick = async () => {
        (dialog().querySelector('erp-version-choice button') as HTMLElement).click();
        await vi.waitFor(() => expect(document.querySelector('[role="option"]')).not.toBeNull());
        ([...document.querySelectorAll<HTMLElement>('[role="option"]')].find((option) => textOf(option).includes('Original')) as HTMLElement).click();
        await settle();
      };

      await pick();
      expect(api.get).not.toHaveBeenCalled();
      await pick();

      expect(api.get).toHaveBeenCalledExactlyOnceWith(3, 0);
      expect(wordsOf(dialog())).toContain('There is a later version, so it is only kept to be looked at.');
      expect(footer()).toEqual(['Document', 'Close']);
    });
  });

  describe('the end', () => {
    it("is Finalise, with the customer's order as far as there is one", async () => {
      api.upload.mockReturnValue(of(proposalFile(40, { kind: 'order' })));
      api.finalise.mockReturnValue(of(sentProposal({ status: 'finalised', customerOrderNumber: '4500099', decidedAt: '2026-12-28T10:00:00+00:00', decidedByName: 'Grace Hopper' })));
      await open(sentProposal(), 'view');

      await press('Finalise');
      await otherWindow();
      await expectNoAxeViolations(top());
      await type("Customer's order number", ' 4500099 ', top());
      await press('Finalise', top);

      await vi.waitFor(() => expect(api.finalise).toHaveBeenCalledExactlyOnceWith(3, { customerOrderNumber: '4500099', customerOrderDate: null, fileId: null, version: 52 }));
      await settle();
      expect(alerts().join()).toContain("The customer's order: 4500099.");
      expect(footer()).toEqual(['Document', 'Reopen', 'Close']);
    });

    it('is Not accepted, with the reason', async () => {
      api.notAccept.mockReturnValue(of(sentProposal({ status: 'not_accepted', notAcceptedReason: 'Too expensive', decidedAt: null })));
      askReason.mockResolvedValue('Too expensive');
      await open(sentProposal(), 'view');

      await press('Not accepted');

      expect(api.notAccept).toHaveBeenCalledExactlyOnceWith(3, 52, 'Too expensive');
      expect(alerts().join()).toContain('Too expensive.');
    });

    it('can be undone with a reason by whoever may', async () => {
      api.reopen.mockReturnValue(of(sentProposal({ reopenReason: 'By mistake' })));
      await open(sentProposal({ status: 'finalised' }), 'view');

      await press('Reopen');

      expect(api.reopen).toHaveBeenCalledExactlyOnceWith(3, 52, 'A longer validity.');
      expect(alerts().join()).toContain('Reopened: By mistake.');
      expect(footer()).toContain('New revision');
    });

    it('does nothing when no reason was given', async () => {
      askReason.mockResolvedValue(null);
      await open(sentProposal(), 'view');

      await press('Not accepted');
      await press('New revision');

      expect(api.notAccept).not.toHaveBeenCalled();
      expect(api.addRevision).not.toHaveBeenCalled();
    });
  });

  describe('its files', () => {
    const attach = async () => {
      const input = dialog().querySelector('input[type="file"]') as HTMLInputElement;
      Object.defineProperty(input, 'files', { value: [new File(['x'], 'drawing.pdf', { type: 'application/pdf' })], configurable: true });
      input.dispatchEvent(new Event('change', { bubbles: true }));
      await settle();
    };

    it('are put in at once, and what was typed meanwhile stays to be saved with the new version', async () => {
      api.upload.mockReturnValue(of(proposalFile(30)));
      api.addFile.mockReturnValue(of(proposalDetail({ files: [proposalFile(30, { fileName: 'drawing.pdf' })], version: 55 })));
      api.update.mockReturnValue(of(proposalDetail()));
      await open();
      await type('Payment terms', 'Net 60');

      await attach();
      await vi.waitFor(() => expect(api.addFile).toHaveBeenCalledExactlyOnceWith(3, 30));
      await settle();
      expect(wordsOf(dialog())).toContain('drawing.pdf');
      await press('Save');

      expect(api.update.mock.calls[0][1]).toMatchObject({ paymentTerms: 'Net 60', version: 55 });
    });

    it('do not hide that somebody else changed the proposal meanwhile', async () => {
      api.upload.mockReturnValue(of(proposalFile(30)));
      api.addFile.mockReturnValue(of(proposalDetail({ files: [proposalFile(30)], shown: proposalVersion({ validityDays: 90 }), version: 58 })));
      api.update.mockReturnValue(refusal(409, 'conflict.stale_record', 'Changed.'));
      await open();
      await type('Payment terms', 'Net 60');

      await attach();
      await vi.waitFor(() => expect(api.addFile).toHaveBeenCalled());
      await settle();
      await press('Save');

      expect(api.update.mock.calls[0][1].version).toBe(51);
    });

    it('are refused in the words of the server, under the box', async () => {
      api.upload.mockReturnValue(refusal(400, 'proposal_file.type', 'Not valid.', { file: ['This kind of file is not taken.'] }));
      await open(sentProposal(), 'view');

      await attach();

      await vi.waitFor(() => expect(wordsOf(dialog())).toContain('This kind of file is not taken.'));
      expect(api.addFile).not.toHaveBeenCalled();
    });

    it('are taken out after a yes, and downloaded with the token of the person', async () => {
      api.removeFile.mockReturnValue(of(sentProposal({ files: [] })));
      await open(sentProposal({ files: [proposalFile(30)] }), 'view');

      await press('Download, note-30.pdf');
      expect(downloads.save).toHaveBeenCalledExactlyOnceWith('/files/3/30', 'note-30.pdf');
      await press('Remove, note-30.pdf');

      expect(api.removeFile).toHaveBeenCalledExactlyOnceWith(3, 30);
      expect(wordsOf(dialog())).toContain('No files yet');
    });
  });

  it('is read again when somebody else moved it on', async () => {
    api.notAccept.mockReturnValue(refusal(409, 'conflict.stale_record', 'Changed.'));
    api.get.mockReturnValue(of(sentProposal({ status: 'finalised' })));
    await open(sentProposal(), 'view');

    await press('Not accepted');

    await vi.waitFor(() => expect(footer()).toContain('Reopen'));
    expect(alerts().join()).toContain('It is shown as it is now.');
  });

  it('says why nothing can be changed in a window that was opened for editing', async () => {
    await open(proposalDetail({ isDeleted: true, shown: proposalVersion({ isChangeable: false, mailIsChangeable: false, canBeSent: false }) }));

    expect(alerts()).toEqual(['This proposal is deleted, so it cannot be changed.']);
    expect(footer()).toEqual(['Document', 'Close']);
  });
});
