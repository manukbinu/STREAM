import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { FileDownloads, MailAccountApi } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseFile } from '../../../../testing/images';
import { additionalDocument, bidApi, bidDocument, enquiryPlan, enquirySupplier, principalDocument, rfqBid, rfqDetail, rfqPrincipal, submittedRfq } from '../../../../testing/rfq';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import type { RfqBid, RfqBidInput, RfqPrincipalInput } from './rfq-bid-models';
import { RfqForm } from './rfq-form';
import type { RfqDetail } from './rfq-models';
import { RfqsApi } from './rfqs-api';

const refusal = (status: number, error: unknown) => throwError(() => new HttpErrorResponse({ status, error }));

/** The ids the upload of an additional document of each tab answers with, so that what the server keeps can be told which tab's it is. */
const TECHNICAL_UPLOAD = 70;
const ICV_UPLOAD = 71;

/** The server's answer to a save of the bid: what was sent, kept, a version later, with the documents that were named (each is a document of the RFQ now). */
const keptBid = (input: RfqBidInput): RfqBid =>
  rfqBid({
    version: input.version + 1,
    biddingAs: input.biddingAs,
    specialInstructions: input.specialInstructions,
    hasTechnicalDeviation: input.hasTechnicalDeviation,
    bidValidityDays: input.bidValidityDays,
    bidderIcvType: input.bidderIcvType,
    bidderIcvScore: input.bidderIcvScore,
    icvCertificateExpiry: input.icvCertificateExpiry,
    isLocalManufacturer: input.isLocalManufacturer,
    prequalification: input.prequalification,
    localSourcing: input.localSourcing,
    documents: (input.documentIds ?? []).map((id) => bidDocument(id, { fileName: id === 40 ? 'offer.pdf' : 'tech-bid.pdf' })),
    additionalDocuments: (input.additionalDocuments ?? []).map(({ id, documentTypeId }) =>
      additionalDocument(id, {
        kind: id === ICV_UPLOAD ? 'icv_additional' : 'technical_additional',
        documentTypeId,
        documentType: documentTypeId === 4 ? 'Principal Quotation' : 'Price Breakdown',
        fileName: id === TECHNICAL_UPLOAD ? 'report.pdf' : id === ICV_UPLOAD ? 'audit.pdf' : 'datasheet.pdf',
      }),
    ),
  });

const keptPrincipal = (input: RfqPrincipalInput) => ({
  version: input.version + 1,
  icvType: input.icvType,
  structure: input.structure,
  icvScore: input.icvScore,
  documents: (input.documents ?? []).map((document) => principalDocument(document.id, { documentTypeId: document.documentTypeId })),
});

describe('RfqForm: the technical details, the bidder ICV and the principal documents', () => {
  const create = vi.fn();
  const update = vi.fn();
  const get = vi.fn();
  const approve = vi.fn();
  const saveBid = vi.fn();
  const savePrincipal = vi.fn();
  const principal = vi.fn();
  const documentTypes = vi.fn();
  const uploadBidFile = vi.fn();
  const view = vi.fn();
  const saveEnquiryPlan = vi.fn();
  const sendEnquiry = vi.fn();
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    allowed = () => true;
    for (const mock of [create, update, get, approve, saveBid, savePrincipal, principal, documentTypes, uploadBidFile, view, saveEnquiryPlan, sendEnquiry]) {
      mock.mockReset();
    }
    saveBid.mockImplementation((_id: number, input: RfqBidInput) => of(keptBid(input)));
    savePrincipal.mockImplementation((_id: number, input: RfqPrincipalInput) => of(keptPrincipal(input)));
    principal.mockReturnValue(of(rfqPrincipal()));
    documentTypes.mockReturnValue(
      of([
        { id: 4, name: 'Principal Quotation' },
        { id: 5, name: 'Price Breakdown' },
      ]),
    );
    // A principal's file comes back with its own name, as a server that said too much would send it: the window must not show it.
    uploadBidFile.mockImplementation((kind: string, file: File) =>
      of(
        kind === 'principal'
          ? { id: 60, fileName: 'Quotation_ACME-Supplies-LLC.pdf', contentType: 'application/pdf', size: file.size }
          : bidDocument(kind === 'technical_additional' ? TECHNICAL_UPLOAD : kind === 'icv_additional' ? ICV_UPLOAD : 40, { kind: kind as never, fileName: file.name, size: file.size }),
      ),
    );
    view.mockResolvedValue('opened');
    saveEnquiryPlan.mockReturnValue(of(enquiryPlan({ version: 7 })));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        {
          provide: RfqsApi,
          useValue: {
            ...bidApi(),
            address: () => '/api/v1/operations/rfqs',
            create,
            update,
            get,
            approve,
            saveBid,
            savePrincipal,
            principal,
            documentTypes,
            uploadBidFile,
            upload: vi.fn(),
            enquiryPlan: () => of(enquiryPlan()),
            saveEnquiryPlan,
            sendEnquiry,
            enquirySheetUrl: (rfqId: number, enquiryId: number) => `/api/v1/operations/rfqs/${rfqId}/enquiries/${enquiryId}/sheet`,
            customers: () => of([{ id: 11, code: 'SED-C001', name: 'Acme Energy LLC' }]),
            rfqTypes: () => of([{ id: 5, code: 'RFQ', name: 'Request for Quotation' }]),
            findItems: () => of([]),
            suppliersOfItem: () => of({ basis: null, suppliers: [] }),
            fileUrl: (rfqId: number, fileId: number) => `/api/v1/operations/rfqs/${rfqId}/files/${fileId}`,
            units: () => of([]),
            productGroups: () => of([]),
            certificates: () => of([]),
            nextItemCode: () => of(null),
          },
        },
        { provide: MailAccountApi, useValue: { get: () => of({ mode: 'smtp', address: 'ada@example.test', canSend: true, problem: null }) } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: FileDownloads, useValue: { save: vi.fn(), download: vi.fn(), view } },
        { provide: ConfirmService, useValue: { ask: vi.fn().mockResolvedValue(true), askReason: vi.fn() } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  /** The principal's tab: it has a select named Type, as the bidder ICV's tab has, so a select of it is looked for here and not in the whole window. */
  const principalTab = () => dialog().querySelector('erp-rfq-principal-documents') as HTMLElement;
  /** The additional documents of one of the two tabs: both tabs have an Add document button, so what is pressed is looked for in the one that is meant. */
  const additionalTab = (kind: 'technical_additional' | 'icv_additional') => dialog().querySelector(`erp-rfq-additional-documents[kind="${kind}"]`) as HTMLElement;
  const topDialog = () => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')].at(-1) as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const hasText = (text: string) => textOf(dialog()).includes(text);
  const tab = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((each) => textOf(each).startsWith(name)) as HTMLButtonElement;
  const tabNames = () => [...dialog().querySelectorAll('[role="tab"]')].map((each) => textOf(each).replace(/\s+\d+$/, ''));
  const selectedTab = () => textOf(dialog().querySelector('[role="tab"][aria-selected="true"]') as Element);
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const alerts = () => [...dialog().querySelectorAll('[role="alert"] .message')].map((message) => textOf(message));
  const buttons = () => [...dialog().querySelectorAll('footer button')].filter((button) => !(button.getAttribute('aria-label') ?? '').startsWith('Print or export')).map((button) => textOf(button));
  const saveButton = () => buttonByName(dialog(), 'Save');
  const saveBidDetails = () => buttonByName(dialog(), 'Save bid details');
  const pdf = (name = 'offer.pdf') => new File(['%PDF-1.7\n%%EOF'], name, { type: 'application/pdf' });

  const approved = (overrides: Partial<RfqDetail> = {}) => rfqDetail({ status: 'approved', isChangeable: false, version: 47, ...overrides });

  async function open(mode: 'create' | 'edit' | 'view', record: RfqDetail | null = null) {
    const ref = TestBed.inject(ModalService).open<RfqForm, RfqDetail, RecordModalData<RfqDetail>>(RfqForm, {
      title: 'RFQ',
      mode,
      size: 'fullscreen',
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form, .reading')).not.toBeNull());
    return ref;
  }

  /** Types what makes the technical details a bid worth saving: 30 days. */
  const typeDays = (days = '30') => typeInto(field('Bid validity'), days);

  describe('the tabs', () => {
    it('are three, after the files and before the suppliers, the last only for a person who may see the principal\'s documents', async () => {
      await open('edit', approved());
      expect(tabNames()).toEqual(['Details', 'Items', 'Files', 'Technical details', 'Bidder ICV', 'Principal documents', 'Suppliers']);
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      allowed = (code) => code !== OPERATIONS_PERMISSIONS.principalDocuments.view;
      await open('edit', rfqDetail());
      expect(tabNames()).toEqual(['Details', 'Items', 'Files', 'Technical details', 'Bidder ICV']);
    });

    it('make no request for the principal\'s part when the person may not see it, and ask for the document types all the same: an additional document of the bid is of one', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.principalDocuments.view;

      await open('edit', rfqDetail());

      expect(principal).not.toHaveBeenCalled();
      expect(documentTypes).toHaveBeenCalledOnce();
    });

    it('ask for no document types of a person who may neither see the principal documents nor edit RFQs: nothing can be added', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.principalDocuments.view && code !== OPERATIONS_PERMISSIONS.rfq.edit;

      await open('edit', rfqDetail());

      expect(principal).not.toHaveBeenCalled();
      expect(documentTypes).not.toHaveBeenCalled();
    });

    it('ask for the principal\'s part of an RFQ that was saved, once, when the window opens, and for nothing of one that is new', async () => {
      await open('edit', rfqDetail());
      expect(principal).toHaveBeenCalledExactlyOnceWith(7);
      expect(documentTypes).toHaveBeenCalledOnce();
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
      principal.mockClear();

      await open('create');
      expect(principal).not.toHaveBeenCalled();
    });

    it('ask for no document types where nothing can be added: a window that is only for looking', async () => {
      await open('view', rfqDetail());

      expect(documentTypes).not.toHaveBeenCalled();
    });

    it('show what the RFQ holds of the bid: the answers, and the documents by their names', async () => {
      await open(
        'view',
        rfqDetail({ bid: rfqBid({ version: 3, biddingAs: 'direct', bidValidityDays: 30, bidderIcvScore: 70.3, documents: [bidDocument(31)] }) }),
      );

      const technical = textOf(dialog().querySelector('erp-rfq-technical-details') as HTMLElement);
      expect(technical).toContain('Direct');
      expect(technical).toMatch(/Bid validity \(in days\)\s*30/);
      // What was not answered says so, and is not a choice waiting to be made.
      expect(technical).toContain('Not answered');
      expect(technical).not.toContain('Select');
    });

    it('show the principal\'s ICV and documents as the server sent them, by their types, and never by what a file was called', async () => {
      principal.mockReturnValue(of(rfqPrincipal({ version: 2, icvType: 'goods_manufacturer', structure: 'consortium', icvScore: 55.5, documents: [principalDocument(41)] })));

      await open('edit', rfqDetail());
      await vi.waitFor(() => expect(hasText('Principal Quotation')).toBe(true));

      expect(hasText('PDF, 240 KB')).toBe(true);
      expect(field('ICV percentage').value).toBe('55.5');
      expect(dialog().innerHTML).not.toContain('ACME');
    });
  });

  describe('a draft, saved', () => {
    it('sends only the bid when only the bid was changed, with the version it was read at, and leaves the RFQ itself alone', async () => {
      const ref = await open('edit', rfqDetail({ bid: rfqBid({ version: 3 }) }));
      await chooseOption(dialog(), 'Representing Agent', 'Direct');
      typeDays();

      saveButton().click();
      const saved = await lastValueFrom(ref.closed);

      expect(update).not.toHaveBeenCalled();
      expect(create).not.toHaveBeenCalled();
      expect(savePrincipal).not.toHaveBeenCalled();
      expect(saveBid).toHaveBeenCalledExactlyOnceWith(7, {
        version: 3,
        biddingAs: 'direct',
        specialInstructions: null,
        hasTechnicalDeviation: null,
        bidValidityDays: 30,
        bidderIcvType: null,
        bidderIcvScore: null,
        icvCertificateExpiry: null,
        isLocalManufacturer: null,
        prequalification: null,
        localSourcing: null,
        documentIds: [],
        additionalDocuments: [],
      });
      expect(saved?.number).toBe('RFQ-26-00001');
      expect(toasts()).toEqual(['RFQ-26-00001 saved.']);
    });

    it('sends the RFQ, the bid and the principal\'s part, in that order, each with its own version, when all three were changed', async () => {
      principal.mockReturnValue(of(rfqPrincipal({ version: 5 })));
      update.mockReturnValue(of(rfqDetail({ title: 'Valves', version: 42, bid: rfqBid({ version: 3 }) })));
      const ref = await open('edit', rfqDetail({ bid: rfqBid({ version: 3 }) }));
      await vi.waitFor(() => expect(principal).toHaveBeenCalled());
      typeInto(field('Title'), 'Valves');
      typeDays();
      await chooseOption(principalTab(), 'Type', 'Service Provider');

      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({ title: 'Valves', version: 41 });
      expect(saveBid).toHaveBeenCalledExactlyOnceWith(7, expect.objectContaining({ version: 3, bidValidityDays: 30 }));
      expect(savePrincipal).toHaveBeenCalledExactlyOnceWith(7, { version: 5, icvType: 'service_provider', structure: null, icvScore: null, documents: [] });
      expect(update.mock.invocationCallOrder[0]).toBeLessThan(saveBid.mock.invocationCallOrder[0]);
      expect(saveBid.mock.invocationCallOrder[0]).toBeLessThan(savePrincipal.mock.invocationCallOrder[0]);
      expect(toasts()).toEqual(['RFQ-26-00001 saved.']);
    });

    it('sends the RFQ as it always did when nothing at all was changed', async () => {
      update.mockReturnValue(of(rfqDetail()));
      const ref = await open('edit', rfqDetail());

      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(update).toHaveBeenCalledOnce();
      expect(saveBid).not.toHaveBeenCalled();
      expect(savePrincipal).not.toHaveBeenCalled();
    });

    it('sends a "No", and an answer that was taken away, as what they are', async () => {
      const ref = await open('edit', rfqDetail({ bid: rfqBid({ version: 3, biddingAs: 'agent', hasTechnicalDeviation: true }) }));
      await chooseOption(dialog(), 'Technical offer has deviation', 'No');
      buttonByName(dialog(), 'Clear selection').click();

      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(saveBid.mock.calls[0][1]).toMatchObject({ hasTechnicalDeviation: false, biddingAs: null });
    });
  });

  describe('a new RFQ', () => {
    it('is made first, and its bid is then saved on it, with the version the RFQ said it had', async () => {
      create.mockReturnValue(of(rfqDetail({ id: 8, number: 'RFQ-26-00002', bid: rfqBid({ version: 0 }) })));
      const ref = await open('create');
      await chooseOption(dialog(), 'Customer', 'SED-C001');
      typeDays('45');

      saveButton().click();
      const saved = await lastValueFrom(ref.closed);

      expect(create).toHaveBeenCalledOnce();
      expect(saveBid).toHaveBeenCalledExactlyOnceWith(8, expect.objectContaining({ version: 0, bidValidityDays: 45, documentIds: [] }));
      expect(create.mock.invocationCallOrder[0]).toBeLessThan(saveBid.mock.invocationCallOrder[0]);
      expect(saved?.number).toBe('RFQ-26-00002');
      expect(saved?.bid.version).toBe(1);
      expect(toasts()).toEqual(['RFQ-26-00002 added.']);
    });

    it('sends nothing of the bid when nothing of it was typed', async () => {
      create.mockReturnValue(of(rfqDetail({ id: 8 })));
      const ref = await open('create');
      await chooseOption(dialog(), 'Customer', 'SED-C001');

      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(saveBid).not.toHaveBeenCalled();
      expect(savePrincipal).not.toHaveBeenCalled();
    });

    it('says what was kept when the bid is refused, stays open, and makes no second RFQ when saved again', async () => {
      create.mockReturnValue(of(rfqDetail({ id: 8, number: 'RFQ-26-00002', version: 1, bid: rfqBid({ version: 0 }) })));
      saveBid.mockReturnValueOnce(refusal(409, { code: 'conflict.stale_record', detail: 'The record was changed by someone else. Reload it and try again.' }));
      const saved = vi.fn();
      const ref = await open('create');
      ref.saved.subscribe(saved);
      await chooseOption(dialog(), 'Customer', 'SED-C001');
      typeDays();

      saveButton().click();

      await vi.waitFor(() => expect(alerts()).toEqual(['The RFQ was saved, but its bid details were not. The record was changed by someone else. Reload it and try again.']));
      // The window is about the RFQ that was made now, and the list is told.
      expect(dialog()).toBeTruthy();
      expect(hasText('Created by')).toBe(true);
      expect(field('Bid validity').value).toBe('30');
      expect(toasts()).toEqual([]);

      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(create).toHaveBeenCalledOnce();
      expect(update).not.toHaveBeenCalled();
      expect(saveBid).toHaveBeenCalledTimes(2);
      expect(saveBid.mock.calls[1][0]).toBe(8);
      expect(toasts()).toEqual(['RFQ-26-00002 saved.']);
    });
  });

  describe('when the server refuses a part of the bid', () => {
    it('puts what is about a field beside the field, and shows the tab that holds it', async () => {
      saveBid.mockReturnValue(refusal(400, { code: 'validation_failed', errors: { bidValidityDays: ['The bid can be valid for at most 999 days.'] } }));
      await open('edit', rfqDetail());
      tab('Items').click();
      typeDays('30');

      saveButton().click();

      await vi.waitFor(() => expect(hasText('The bid can be valid for at most 999 days.')).toBe(true));
      await vi.waitFor(() => expect(selectedTab()).toContain('Technical details'));
      expect(tab('Technical details').hasAttribute('data-error')).toBe(true);
      expect(alerts()).toEqual([]);
    });

    it('says what is about the documents as a whole above the tabs, and what no field can take', async () => {
      saveBid.mockReturnValue(
        refusal(400, { code: 'validation_failed', errors: { documentIds: ['One of the files is no longer there. Attach it again.'], somethingElse: ['Something else is wrong.'] } }),
      );
      await open('edit', rfqDetail());
      typeDays();

      saveButton().click();

      await vi.waitFor(() => expect(alerts()).toEqual(expect.arrayContaining(['One of the files is no longer there. Attach it again.', 'Something else is wrong.'])));
    });

    it('says that somebody else changed it, and keeps what was typed', async () => {
      saveBid.mockReturnValue(refusal(409, { code: 'conflict.stale_record', detail: 'The record was changed by someone else. Reload it and try again.' }));
      await open('edit', rfqDetail());
      typeDays();

      saveButton().click();

      await vi.waitFor(() => expect(alerts()).toContain('The record was changed by someone else. Reload it and try again.'));
      expect(field('Bid validity').value).toBe('30');
    });

    it('says that the bid was kept when the principal\'s part is refused, and sends only the principal\'s part when saved again', async () => {
      savePrincipal.mockReturnValueOnce(refusal(409, { code: 'conflict.stale_record', detail: 'The record was changed by someone else. Reload it and try again.' }));
      principal.mockReturnValue(of(rfqPrincipal({ version: 5 })));
      const ref = await open('edit', rfqDetail({ bid: rfqBid({ version: 3 }) }));
      await vi.waitFor(() => expect(principal).toHaveBeenCalled());
      typeDays();
      await chooseOption(principalTab(), 'Type', 'Service Provider');

      saveButton().click();

      await vi.waitFor(() => expect(alerts()).toEqual(['The bid details were saved, but the principal documents were not. The record was changed by someone else. Reload it and try again.']));
      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(saveBid).toHaveBeenCalledOnce();
      expect(savePrincipal).toHaveBeenCalledTimes(2);
      expect(savePrincipal.mock.calls[1][1]).toMatchObject({ version: 5, icvType: 'service_provider' });
    });

    it('says that the RFQ and the bid were kept when the principal\'s part is refused after both', async () => {
      savePrincipal.mockReturnValueOnce(refusal(400, { code: 'validation_failed', errors: { icvScore: ['The percentage is wrong.'] } }));
      update.mockReturnValue(of(rfqDetail({ title: 'Valves', version: 42 })));
      await open('edit', rfqDetail());
      await vi.waitFor(() => expect(principal).toHaveBeenCalled());
      typeInto(field('Title'), 'Valves');
      typeDays();
      await chooseOption(principalTab(), 'Type', 'Service Provider');

      saveButton().click();

      await vi.waitFor(() => expect(alerts()).toEqual(['The RFQ and its bid details were saved, but the principal documents were not. Put right what is marked.']));
      expect(hasText('The percentage is wrong.')).toBe(true);
      await vi.waitFor(() => expect(selectedTab()).toContain('Principal documents'));
    });
  });

  describe('what is typed wrong', () => {
    it.each([
      ['the days of the bid', 'Bid validity', '0', 'Technical details', 'Enter a whole number of days, from 1 to 999.'],
      ['the score of the bidder\'s ICV', 'ICV certificate score', '120', 'Bidder ICV', 'Enter a percentage from 0 to 100, with at most two decimals.'],
      ['the principal\'s percentage', 'ICV percentage', '5.123', 'Principal documents', 'Enter a percentage from 0 to 100, with at most two decimals.'],
    ])('stops Save, and shows the tab, marks it and puts the focus on the field: %s', async (_what, label, text, tabName, words) => {
      await open('edit', rfqDetail());
      await vi.waitFor(() => expect(principal).toHaveBeenCalled());
      tab('Items').click();
      await vi.waitFor(() => expect(selectedTab()).toContain('Items'));
      typeInto(field(label), text);

      saveButton().click();

      await vi.waitFor(() => expect(selectedTab()).toContain(tabName));
      await vi.waitFor(() => expect(tab(tabName).hasAttribute('data-error')).toBe(true));
      expect(hasText(words)).toBe(true);
      await vi.waitFor(() => expect(document.activeElement).toBe(field(label)));
      expect(update).not.toHaveBeenCalled();
      expect(saveBid).not.toHaveBeenCalled();
      expect(savePrincipal).not.toHaveBeenCalled();
    });
  });

  describe('the documents', () => {
    it('are attached in a small window, sent ahead of the save, and named by their ids in it', async () => {
      const ref = await open('edit', rfqDetail({ bid: rfqBid({ version: 3 }) }));

      buttonByName(dialog(), 'Attach, Technical bid details').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(2));
      chooseFile(topDialog(), pdf('offer.pdf'));
      buttonByName(topDialog(), 'Save').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(1));
      expect(uploadBidFile).toHaveBeenCalledWith('technical_bid', expect.objectContaining({ name: 'offer.pdf' }));
      expect(hasText('offer.pdf')).toBe(true);

      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(saveBid.mock.calls[0][1]).toMatchObject({ version: 3, documentIds: [40] });
    });

    it('can be removed, which sends the others only', async () => {
      const ref = await open('edit', rfqDetail({ bid: rfqBid({ version: 3, documents: [bidDocument(31), bidDocument(32, { kind: 'catalogue', fileName: 'datasheet.pdf' })] }) }));

      buttonByName(dialog(), 'Remove, Technical bid details').click();
      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(saveBid.mock.calls[0][1]).toMatchObject({ documentIds: [32] });
    });

    it('can be looked at once they are saved: in a tab when it is a PDF or a picture (which the download service decides), from the address of the RFQ', async () => {
      await open('edit', rfqDetail({ bid: rfqBid({ version: 3, documents: [bidDocument(31)] }) }));

      buttonByName(dialog(), 'View, Technical bid details').click();

      await vi.waitFor(() => expect(view).toHaveBeenCalledExactlyOnceWith('/api/v1/operations/rfqs/7/bid-documents/31/file', 'tech-bid.pdf'));
    });

    it('of the principal are added, sent as a principal\'s, and named by their ids and types in the save, and what the server called the file is never shown', async () => {
      principal.mockReturnValue(of(rfqPrincipal({ version: 5 })));
      const ref = await open('edit', rfqDetail());
      await vi.waitFor(() => expect(principal).toHaveBeenCalled());

      buttonByName(principalTab(), 'Add document').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(2));
      await chooseOption(topDialog(), 'Document type', 'Price Breakdown');
      chooseFile(topDialog(), pdf('breakdown.pdf'));
      buttonByName(topDialog(), 'Save').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(1));

      expect(uploadBidFile).toHaveBeenCalledWith('principal', expect.objectContaining({ name: 'breakdown.pdf' }));
      expect(hasText('Price Breakdown')).toBe(true);
      expect(dialog().innerHTML).not.toContain('ACME');
      expect(textOf(tab('Principal documents'))).toBe('Principal documents 1');

      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(savePrincipal).toHaveBeenCalledExactlyOnceWith(7, { version: 5, icvType: null, structure: null, icvScore: null, documents: [{ id: 60, documentTypeId: 5 }] });
    });
  });

  describe('the additional documents', () => {
    const attach = async (kind: 'technical_additional' | 'icv_additional', type: string, name: string) => {
      buttonByName(additionalTab(kind), 'Add document').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(2));
      await chooseOption(topDialog(), 'Document type', type);
      chooseFile(topDialog(), pdf(name));
      buttonByName(topDialog(), 'Save').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(1));
    };

    it('are a section of each of the two tabs, under the entries of the sheet, which stay as they are', async () => {
      await open('edit', rfqDetail());

      for (const kind of ['technical_additional', 'icv_additional'] as const) {
        expect(textOf(additionalTab(kind))).toContain('Additional documents');
        expect(buttonByName(additionalTab(kind), 'Add document')).toBeTruthy();
      }
      // The entries are still there, one file each.
      expect(buttonByName(dialog(), 'Attach, Technical bid details')).toBeTruthy();
      expect(buttonByName(dialog(), 'Attach, ICV certificate')).toBeTruthy();
    });

    it('are added on each tab, sent ahead as that tab\'s kind, kept apart by tab, and named by their ids and types in the save', async () => {
      const ref = await open('edit', rfqDetail({ bid: rfqBid({ version: 3 }) }));

      await attach('technical_additional', 'Price Breakdown', 'report.pdf');
      await attach('icv_additional', 'Principal Quotation', 'audit.pdf');

      expect(uploadBidFile).toHaveBeenCalledWith('technical_additional', expect.objectContaining({ name: 'report.pdf' }));
      expect(uploadBidFile).toHaveBeenCalledWith('icv_additional', expect.objectContaining({ name: 'audit.pdf' }));
      expect(textOf(additionalTab('technical_additional'))).toContain('report.pdf');
      expect(textOf(additionalTab('technical_additional'))).not.toContain('audit.pdf');
      expect(textOf(additionalTab('icv_additional'))).toContain('audit.pdf');
      expect(textOf(additionalTab('icv_additional'))).not.toContain('report.pdf');

      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(saveBid).toHaveBeenCalledExactlyOnceWith(
        7,
        expect.objectContaining({
          version: 3,
          documentIds: [],
          additionalDocuments: [
            { id: TECHNICAL_UPLOAD, documentTypeId: 5 },
            { id: ICV_UPLOAD, documentTypeId: 4 },
          ],
        }),
      );
      expect(update).not.toHaveBeenCalled();
      expect(savePrincipal).not.toHaveBeenCalled();
    });

    it('show what the RFQ holds, by the name of the file and its type, each on its own tab', async () => {
      await open(
        'view',
        rfqDetail({ bid: rfqBid({ version: 3, additionalDocuments: [additionalDocument(81), additionalDocument(82, { kind: 'icv_additional', fileName: 'audit.pdf', documentType: 'Principal Quotation' })] }) }),
      );

      expect(textOf(additionalTab('technical_additional'))).toContain('datasheet.pdf');
      expect(textOf(additionalTab('technical_additional'))).toContain('Price Breakdown');
      expect(textOf(additionalTab('icv_additional'))).toContain('audit.pdf');
      expect(textOf(additionalTab('icv_additional'))).toContain('Principal Quotation');
      // A window for looking has no way to add, change or delete one.
      expect(() => buttonByName(additionalTab('technical_additional'), 'Add document')).toThrow();
      expect(() => buttonByName(dialog(), 'Edit, Price Breakdown, no. 1')).toThrow();
    });

    it('can be taken away, which sends the others only, and can be looked at once they are saved', async () => {
      const ref = await open('edit', rfqDetail({ bid: rfqBid({ version: 3, additionalDocuments: [additionalDocument(81), additionalDocument(82, { kind: 'icv_additional', fileName: 'audit.pdf' })] }) }));

      buttonByName(additionalTab('technical_additional'), 'View, Price Breakdown, no. 1').click();
      await vi.waitFor(() => expect(view).toHaveBeenCalledExactlyOnceWith('/api/v1/operations/rfqs/7/bid-documents/81/file', 'datasheet.pdf'));

      buttonByName(additionalTab('technical_additional'), 'Delete, Price Breakdown, no. 1').click();
      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(saveBid.mock.calls[0][1]).toMatchObject({ additionalDocuments: [{ id: 82, documentTypeId: 5 }] });
    });

    it('are kept whole when only something else of the bid was changed, and are what the server answers with afterwards', async () => {
      const ref = await open('edit', rfqDetail({ bid: rfqBid({ version: 3, additionalDocuments: [additionalDocument(81)] }) }));
      typeDays();

      saveButton().click();
      await lastValueFrom(ref.closed);

      expect(saveBid.mock.calls[0][1]).toMatchObject({ bidValidityDays: 30, additionalDocuments: [{ id: 81, documentTypeId: 5 }] });
    });

    it('can be added to an RFQ that cannot be changed any more: Save bid details sends them, and the window stays open', async () => {
      const ref = await open('edit', approved({ bid: rfqBid({ version: 3 }) }));
      const closed = vi.fn();
      void lastValueFrom(ref.closed, { defaultValue: undefined }).then(closed);

      await attach('technical_additional', 'Price Breakdown', 'report.pdf');
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));
      saveBidDetails().click();

      await vi.waitFor(() => expect(saveBid).toHaveBeenCalledExactlyOnceWith(7, expect.objectContaining({ version: 3, additionalDocuments: [{ id: TECHNICAL_UPLOAD, documentTypeId: 5 }] })));
      await vi.waitFor(() => expect(toasts()).toEqual(['Bid details saved']));
      expect(update).not.toHaveBeenCalled();
      expect(closed).not.toHaveBeenCalled();
      // What the server kept is what the window shows, and there is nothing left to save.
      expect(textOf(additionalTab('technical_additional'))).toContain('report.pdf');
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(true));
    });

    it('say, when the server refuses one, what it says above the tabs, with the other words about the documents, and keep the window open', async () => {
      saveBid.mockReturnValueOnce(refusal(400, { code: 'rfq_bid.document_type_unavailable', errors: { additionalDocuments: ['One of the document types cannot be chosen.'] } }));
      await open('edit', rfqDetail({ bid: rfqBid({ version: 3, additionalDocuments: [additionalDocument(81)] }) }));
      typeDays();

      saveButton().click();

      await vi.waitFor(() => expect(alerts().join(' ')).toContain('One of the document types cannot be chosen.'));
      expect(dialog()).toBeTruthy();
    });

    it('has no accessibility violations on either tab', async () => {
      await open('edit', rfqDetail({ bid: rfqBid({ version: 3, additionalDocuments: [additionalDocument(81), additionalDocument(82, { kind: 'icv_additional', fileName: 'audit.pdf' })] }) }));

      await expectNoAxeViolations(additionalTab('technical_additional'));
      await expectNoAxeViolations(additionalTab('icv_additional'));
    });
  });

  describe('an RFQ that cannot be changed', () => {
    it('lets the bid be changed all the same: the fields of the RFQ are off, those of the bid are on, and Save bid details waits for something to save', async () => {
      await open('edit', approved({ bid: rfqBid({ version: 3 }) }));

      expect(field('Title').disabled).toBe(true);
      expect(field('Bid validity').disabled).toBe(false);
      expect(field('ICV certificate score').disabled).toBe(false);
      expect(buttons()).toEqual(['Save bid details', 'Close']);
      expect(saveBidDetails().disabled).toBe(true);

      typeDays();

      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));
    });

    it('says what can still be changed, and how to save it', async () => {
      await open('edit', approved());

      expect(hasText('This RFQ is approved, so it cannot be changed.')).toBe(true);
      expect(hasText('You can still change the technical details, the bidder ICV and the principal documents. Save them with Save bid details.')).toBe(true);
    });

    it('leaves the principal documents out of what it says to a person who may not see them', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.principalDocuments.view;
      await open('edit', approved());

      expect(hasText('You can still change the technical details and the bidder ICV. Save them with Save bid details.')).toBe(true);
    });

    it('saves the bid on Save bid details, says so, and stays open, with nothing sent for the RFQ', async () => {
      const ref = await open('edit', approved({ bid: rfqBid({ version: 3 }) }));
      const closed = vi.fn();
      void lastValueFrom(ref.closed, { defaultValue: undefined }).then(closed);
      await chooseOption(dialog(), 'Representing Agent', 'Agent');
      typeDays();
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));

      saveBidDetails().click();

      await vi.waitFor(() => expect(saveBid).toHaveBeenCalledExactlyOnceWith(7, expect.objectContaining({ version: 3, biddingAs: 'agent', bidValidityDays: 30 })));
      await vi.waitFor(() => expect(toasts()).toEqual(['Bid details saved']));
      expect(update).not.toHaveBeenCalled();
      expect(savePrincipal).not.toHaveBeenCalled();
      expect(closed).not.toHaveBeenCalled();
      expect(dialog()).toBeTruthy();
      // What was saved is what the window holds, at the version the server gave it, and nothing is left to save.
      expect(field('Bid validity').value).toBe('30');
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(true));

      typeDays('60');
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));
      saveBidDetails().click();
      await vi.waitFor(() => expect(saveBid).toHaveBeenCalledTimes(2));
      expect(saveBid.mock.calls[1][1]).toMatchObject({ version: 4, bidValidityDays: 60 });
    });

    it('saves the principal\'s part after the bid, and says which was kept when the second is refused, above the tabs', async () => {
      savePrincipal.mockReturnValue(refusal(403, { code: 'auth.permission_denied', detail: 'You may not change the principal documents.' }));
      principal.mockReturnValue(of(rfqPrincipal({ version: 5 })));
      await open('edit', approved());
      await vi.waitFor(() => expect(principal).toHaveBeenCalled());
      typeDays();
      await chooseOption(principalTab(), 'Type', 'Goods Manufacturer');

      saveBidDetails().click();

      await vi.waitFor(() => expect(alerts()).toEqual(['The bid details were saved, but the principal documents were not. You may not change the principal documents.']));
      expect(saveBid).toHaveBeenCalledOnce();
      expect(toasts()).toEqual([]);
      // What was kept is no longer left to save, and what was not still is.
      expect(saveBidDetails().disabled).toBe(false);
    });

    it('puts what is about a field beside it, and shows its tab, when the server refuses the bid', async () => {
      saveBid.mockReturnValue(refusal(400, { code: 'validation_failed', errors: { bidderIcvScore: ['The score is wrong.'] } }));
      await open('edit', approved());
      typeInto(field('ICV certificate score'), '70');
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));

      saveBidDetails().click();

      await vi.waitFor(() => expect(hasText('The score is wrong.')).toBe(true));
      await vi.waitFor(() => expect(selectedTab()).toContain('Bidder ICV'));
      expect(tab('Bidder ICV').hasAttribute('data-error')).toBe(true);
    });

    it('sends nothing, and shows the tab, when what was typed is wrong', async () => {
      await open('edit', approved());
      tab('Files').click();
      typeInto(field('Bid validity'), '0');
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));

      saveBidDetails().click();

      await vi.waitFor(() => expect(selectedTab()).toContain('Technical details'));
      expect(hasText('Enter a whole number of days, from 1 to 999.')).toBe(true);
      expect(saveBid).not.toHaveBeenCalled();
    });

    it('makes Save bid details the filled button while a tab of the bid is shown, and Close the plain one then', async () => {
      await open('edit', approved());
      const variant = (button: HTMLButtonElement) => button.getAttribute('data-variant');
      // The window has a Close of its own in the header: the one that is meant is the footer's.
      const close = () => buttonByName(dialog().querySelector('footer') as HTMLElement, 'Close');
      const both = () => [variant(saveBidDetails()), variant(close())];

      // On the details of the RFQ it is Close that is filled, as it was; on a tab of the bid it is the button that saves it.
      expect(both()).toEqual(['secondary', 'primary']);

      tab('Technical details').click();
      await vi.waitFor(() => expect(both()).toEqual(['primary', 'secondary']));

      tab('Files').click();
      await vi.waitFor(() => expect(both()).toEqual(['secondary', 'primary']));
    });

    it('asks before it is closed with something of the bid that was not saved, and not once it was', async () => {
      const ref = await open('edit', approved({ bid: rfqBid({ version: 3 }) }));
      typeDays();
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));

      const closing = ref.requestClose();
      await vi.waitFor(() => expect(textOf(document.body)).toContain('Discard changes?'));
      buttonByName(document.body, 'Keep editing').click();
      expect(await closing).toBe(false);

      saveBidDetails().click();
      await vi.waitFor(() => expect(toasts()).toEqual(['Bid details saved']));
      expect(await ref.requestClose()).toBe(true);
    });

    it('is the same for an RFQ that is waiting for approval and one that was sent', async () => {
      await open('edit', submittedRfq());
      expect(buttons()).toEqual(['Save bid details', 'Close']);
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      await open('edit', approved({ status: 'sent' }));
      expect(buttons()).toEqual(['Save bid details', 'Close']);
    });

    it('has the bid read-only, and nothing to save, for a person who may not edit RFQs', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.edit;
      await open('edit', approved({ bid: rfqBid({ biddingAs: 'agent', bidValidityDays: 30 }) }));

      expect(buttons()).toEqual(['Close']);
      expect(dialog().querySelector('erp-rfq-technical-details input, erp-rfq-technical-details textarea')).toBeNull();
      expect(hasText('Agent')).toBe(true);
    });

    it('has the bid read-only, and nothing to save, for a person who may change the principal documents but not the RFQ\'s bid', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.edit && code !== OPERATIONS_PERMISSIONS.principalDocuments.edit;
      await open('edit', approved());

      expect(buttons()).toEqual(['Close']);
      expect(saveBid).not.toHaveBeenCalled();
    });

    it('lets a person who may edit RFQs but not change the principal documents change everything but them', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.principalDocuments.edit;
      await open('edit', approved());
      await vi.waitFor(() => expect(principal).toHaveBeenCalled());

      expect(field('Bid validity').disabled).toBe(false);
      expect(dialog().querySelector('erp-rfq-principal-documents input')).toBeNull();
      expect(() => buttonByName(principalTab(), 'Add document')).toThrow();
    });

    it('has no bid to change when the RFQ is deleted', async () => {
      await open('edit', { ...approved(), isDeleted: true });

      expect(buttons()).toEqual(['Close']);
      expect(hasText('You can still change')).toBe(false);
    });

    it('is offered for editing, by Edit, when it is only being looked at, to a person who may edit RFQs', async () => {
      const ref = await open('view', approved());

      expect(buttons()).toEqual(['Edit', 'Close']);
      buttonByName(dialog(), 'Edit').click();

      expect(typeof (await lastValueFrom(ref.closed))).toBe('symbol');
    });

    it('is not offered for editing when it is deleted', async () => {
      await open('view', { ...approved(), isDeleted: true });

      expect(buttons()).toEqual(['Close']);
    });
  });

  describe('what was typed in the bid, and is not saved', () => {
    it('is still there, and still to be saved, when an approver approves the RFQ from the same window', async () => {
      approve.mockReturnValue(of(rfqDetail({ status: 'approved', isChangeable: false, version: 43, approverRoleName: 'Buyers', statusChangedByName: 'Omar Said', statusChangedAt: '2026-12-12T11:00:00Z' })));
      await open('edit', submittedRfq({ canApprove: true, bid: rfqBid({ version: 3 }) }));
      typeDays('45');
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));

      buttonByName(dialog(), 'Approve').click();
      await vi.waitFor(() => expect(approve).toHaveBeenCalledWith(7));
      await vi.waitFor(() => expect(hasText('This RFQ is approved, so it cannot be changed.')).toBe(true));

      expect(field('Bid validity').value).toBe('45');
      expect(saveBidDetails().disabled).toBe(false);
      saveBidDetails().click();
      await vi.waitFor(() => expect(saveBid).toHaveBeenCalledExactlyOnceWith(7, expect.objectContaining({ version: 3, bidValidityDays: 45 })));
    });

    it('takes what the server says instead, when nothing was typed', async () => {
      approve.mockReturnValue(of(rfqDetail({ status: 'approved', isChangeable: false, version: 43, bid: rfqBid({ version: 4, bidValidityDays: 90 }) })));
      await open('edit', submittedRfq({ canApprove: true }));
      expect(field('Bid validity').value).toBe('');

      buttonByName(dialog(), 'Approve').click();

      await vi.waitFor(() => expect(field('Bid validity').value).toBe('90'));
    });

    it('is still there, and still to be saved, when the first enquiry goes and the RFQ is read again', async () => {
      sendEnquiry.mockReturnValue(
        of(enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3, { status: 'sent', canBeSent: false, sentAt: '2026-12-13T09:41:00+00:00', sentByName: 'Ada Lovelace' }), enquirySupplier(8)] })),
      );
      get.mockReturnValue(of(approved({ status: 'sent', version: 48, bid: rfqBid({ version: 3 }) })));
      await open('edit', approved({ bid: rfqBid({ version: 3 }) }));
      typeDays('45');
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));
      tab('Suppliers').click();
      await vi.waitFor(() => expect(dialog().querySelector('erp-rfq-supplier-card')).not.toBeNull());

      buttonByName(dialog(), 'Send to supplier SED-S003 · Example Supplies LLC').click();
      await vi.waitFor(() => expect(sendEnquiry).toHaveBeenCalled());
      await vi.waitFor(() => expect(get).toHaveBeenCalledWith(7));
      await vi.waitFor(() => expect(textOf(dialog().querySelector('.facts') as HTMLElement)).toContain('Sent'));

      expect(field('Bid validity').value).toBe('45');
      expect(saveBidDetails().disabled).toBe(false);
    });

    it('is not taken for saved by the Suppliers tab, which saves what it holds and says it has nothing more to save', async () => {
      const ref = await open('edit', approved({ bid: rfqBid({ version: 3 }) }));
      typeDays();
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));
      tab('Suppliers').click();
      await vi.waitFor(() => expect(dialog().querySelector('erp-rfq-supplier-card')).not.toBeNull());
      typeInto(fieldByLabel(dialog(), 'Subject'), 'Changed RFQ-26-00001');
      await vi.waitFor(() => expect(buttonByName(dialog(), 'Save').disabled).toBe(false));
      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(toasts()).toContain('The suppliers are saved.'));

      // The suppliers are saved; the bid is not, and closing says so.
      const closing = ref.requestClose();
      await vi.waitFor(() => expect(textOf(document.body)).toContain('Discard changes?'));
      buttonByName(document.body, 'Keep editing').click();
      expect(await closing).toBe(false);
      expect(saveBidDetails().disabled).toBe(false);
    });

    it('does not take the words of the Suppliers tab for saved when the bid is', async () => {
      const ref = await open('edit', approved({ bid: rfqBid({ version: 3 }) }));
      tab('Suppliers').click();
      await vi.waitFor(() => expect(dialog().querySelector('erp-rfq-supplier-card')).not.toBeNull());
      typeInto(fieldByLabel(dialog(), 'Subject'), 'Changed RFQ-26-00001');
      await vi.waitFor(() => expect(buttonByName(dialog(), 'Save').disabled).toBe(false));
      tab('Technical details').click();
      typeDays();
      await vi.waitFor(() => expect(saveBidDetails().disabled).toBe(false));
      saveBidDetails().click();
      await vi.waitFor(() => expect(toasts()).toEqual(['Bid details saved']));

      // The bid is saved; the words about the suppliers are not, and closing says so.
      const closing = ref.requestClose();
      await vi.waitFor(() => expect(textOf(document.body)).toContain('Discard changes?'));
      buttonByName(document.body, 'Keep editing').click();
      expect(await closing).toBe(false);
    });
  });

  describe('what it never offers', () => {
    it('offers no way to add the missing items to an RFQ that cannot be changed, though its bid can', async () => {
      await open('edit', approved({ lines: [] }));

      expect(hasText('Add the missing items')).toBe(false);
    });
  });

  describe('accessibility', () => {
    it('has no violations in a draft, with each tab of the bid shown', async () => {
      await open('edit', rfqDetail({ bid: rfqBid({ biddingAs: 'direct', documents: [bidDocument(31)] }) }));
      await vi.waitFor(() => expect(principal).toHaveBeenCalled());

      for (const name of ['Technical details', 'Bidder ICV', 'Principal documents']) {
        tab(name).click();
        await vi.waitFor(() => expect(selectedTab()).toContain(name));
        await expectNoAxeViolations(dialog());
      }
    });

    it('has none in the window of an RFQ that cannot be changed, with the bid in view', async () => {
      await open('edit', approved({ bid: rfqBid({ documents: [bidDocument(31)] }) }));
      tab('Technical details').click();
      await vi.waitFor(() => expect(selectedTab()).toContain('Technical details'));

      await expectNoAxeViolations(dialog());
    });

    it('has none when the bid is only being looked at', async () => {
      await open('view', approved({ bid: rfqBid({ biddingAs: 'agent', isLocalManufacturer: true, documents: [bidDocument(31)] }) }));
      tab('Bidder ICV').click();
      await vi.waitFor(() => expect(selectedTab()).toContain('Bidder ICV'));

      await expectNoAxeViolations(dialog());
    });
  });
});
