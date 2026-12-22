import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ApiError, FileDownloads } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { fieldNamed, wordsUnder } from '../../../../testing/item-lines';
import { chooseFromLookup } from '../../../../testing/lookup';
import { answeredSheet, pricedLine, quotationDetail, quotationDraft, quotationFile, quotationLine, quotationMail, quotationVersion, revisionDraft, unknownSupplier, waitingRevision } from '../../../../testing/quotation';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqsApi } from '../rfqs/rfqs-api';
import { answerRow } from './quotation-answers';
import { QuotationForm, placeAnswers } from './quotation-form';
import type { MadeRevision, QuotationDetail } from './quotation-models';
import { QuotationsApi } from './quotations-api';

const refusal = (status: number, code: string, message: string, errors: Record<string, string[]> = {}) => throwError(() => new ApiError(status, code, message, errors));

describe('placeAnswers', () => {
  const rows = [1, 2, 3].map((number) => answerRow(quotationLine(number), 'USD'));

  it('puts what is wrong beside the field of the item that was sent, wherever it is in the table', () => {
    // Only the second and the third were sent.
    expect(placeAnswers({ 'lines[0].unitPrice': ['Too many decimals.'], 'lines[1].deliveryDays': ['Too many days.'] }, rows.slice(1), rows)).toEqual({
      'lines.1.unitPrice': ['Too many decimals.'],
      'lines.2.deliveryDays': ['Too many days.'],
    });
  });

  it('tells what has no field in the table by its item, and what is about all of them or about the files as it is', () => {
    expect(placeAnswers({ 'lines[0].remarks': ['It is too long.'], lines: ['The items have changed.'], 'fileIds[0]': ['It is gone.'], remarks: ['It is too long.'] }, rows.slice(2), rows)).toEqual({
      'Item 3': ['Item 3: It is too long.'],
      'The items': ['The items have changed.'],
      'The files': ['It is gone.'],
      remarks: ['It is too long.'],
    });
  });
});

describe('QuotationForm', () => {
  const api = {
    get: vi.fn<QuotationsApi['get']>(),
    create: vi.fn<QuotationsApi['create']>(),
    saveAnswers: vi.fn<QuotationsApi['saveAnswers']>(),
    check: vi.fn<QuotationsApi['check']>(),
    chooseSupplier: vi.fn<QuotationsApi['chooseSupplier']>(),
    rfqChoices: vi.fn<QuotationsApi['rfqChoices']>(),
    supplierChoices: vi.fn<QuotationsApi['supplierChoices']>(),
    draft: vi.fn<QuotationsApi['draft']>(),
    upload: vi.fn<QuotationsApi['upload']>(),
    usePrices: vi.fn<QuotationsApi['usePrices']>(),
    revisionDraft: vi.fn<QuotationsApi['revisionDraft']>(),
    addRevision: vi.fn<QuotationsApi['addRevision']>(),
    sendRevision: vi.fn<QuotationsApi['sendRevision']>(),
    removeRevision: vi.fn<QuotationsApi['removeRevision']>(),
    fileUrl: (id: number, fileId: number) => `/files/${id}/${fileId}`,
    sheetUrl: (id: number, version: number) => `/sheets/${id}/${version}`,
  };
  const ask = vi.fn<ConfirmService['ask']>();
  const saveFile = vi.fn<FileDownloads['save']>();
  const downloadFile = vi.fn<FileDownloads['download']>();
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    for (const mock of Object.values(api)) {
      if (vi.isMockFunction(mock)) {
        mock.mockReset();
      }
    }
    api.rfqChoices.mockReturnValue(
      of([
        { id: 7, number: 'RFQ-26-00001', title: 'Pumps', status: 'sent' },
        { id: 8, number: 'RFQ-26-00002', title: 'Valves', status: 'approved' },
      ]),
    );
    api.supplierChoices.mockReturnValue(
      of([
        { id: 3, code: 'SED-S003', name: 'Example Supplies LLC', wasAsked: true, quotationId: null, quotationNumber: null },
        { id: 8, code: 'SED-S008', name: 'Sample Trading FZE', wasAsked: true, quotationId: null, quotationNumber: null },
      ]),
    );
    api.draft.mockReturnValue(of(quotationDraft()));
    ask.mockReset().mockResolvedValue(true);
    saveFile.mockReset().mockResolvedValue(undefined);
    downloadFile.mockReset().mockResolvedValue('RFQ-26-00001 Original.pdf');
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: QuotationsApi, useValue: api },
        { provide: RfqsApi, useValue: { units: () => of([]), findItems: () => of([]) } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask } },
        { provide: FileDownloads, useValue: { save: saveFile, download: downloadFile } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  /** The quotation's window, which is under any other that it opens. */
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  /** The window on top. */
  const top = () => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')].at(-1) as HTMLElement;
  const dialogs = () => document.querySelectorAll('[role="dialog"]').length;
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const alerts = () => [...dialog().querySelectorAll('erp-alert')].map((alert) => textOf(alert));
  const tab = (name: string) => [...dialog().querySelectorAll<HTMLElement>('[role="tab"]')].find((each) => textOf(each).startsWith(name)) as HTMLElement;
  const shownTab = () => textOf(dialog().querySelector('[role="tab"][aria-selected="true"]') as HTMLElement);
  const has = (name: string) => [...dialog().querySelectorAll('button')].some((button) => (button.getAttribute('aria-label') ?? textOf(button)) === name);
  const press = async (name: string, root: () => HTMLElement = dialog) => {
    buttonByName(root(), name).click();
    await settle();
  };
  const go = async (name: string) => {
    tab(name).click();
    await settle();
  };

  async function open(record: QuotationDetail | null, mode: 'create' | 'edit' | 'view' = record === null ? 'create' : 'edit') {
    const ref = TestBed.inject(ModalService).open<QuotationForm, QuotationDetail, RecordModalData<QuotationDetail>>(QuotationForm, {
      title: 'Supplier quotation',
      mode,
      size: 'fullscreen',
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog()?.querySelector('form, .reading')).toBeInstanceOf(HTMLElement));
    await settle();
    const saved = vi.fn();
    const closed = vi.fn();
    ref.saved.subscribe(saved);
    ref.closed.subscribe(closed);
    return { ref, saved, closed };
  }

  describe('looked at', () => {
    it('says what it is above the tabs, and shows the latest version as words', async () => {
      const quotation = quotationDetail({
        status: 'checked',
        checkedAt: '2026-12-15T10:00:00+00:00',
        checkedByName: 'Ada Lovelace',
        versions: [quotationVersion(0, { lines: [pricedLine(1)], isAnswered: true, canAnswer: false }), quotationVersion(1, { lines: [pricedLine(1, { unitPrice: 10 })], supplierReference: 'Q-77', validUntil: '2027-01-31', answeredAt: '2026-12-15T09:00:00+00:00', answeredByName: 'Ada Lovelace' })],
      });
      await open(quotation, 'view');

      const text = textOf(dialog());
      for (const words of ['RFQ-26-00001', 'Pumps', 'SED-S003 · Example Supplies LLC', 'Checked', 'from a mail', 'by Ada Lovelace', 'Example Branch', '10.00 USD', 'Put in by Ada Lovelace on 15 Dec 2026', 'Q-77', '31 January 2027']) {
        expect(text).toContain(words);
      }
      expect(dialog().querySelector('a')?.getAttribute('href')).toBe('/operations/rfqs?view=7');
      expect(dialog().querySelector('input[aria-label^="Unit price"]')).toBeNull();
      expect(shownTab()).toBe('Quotation');
    });

    it('has every version to choose from, the latest first, and shows the one that is chosen', async () => {
      await open(quotationDetail({ versions: [quotationVersion(0, { lines: [pricedLine(1)] }), quotationVersion(1, { lines: [pricedLine(1, { unitPrice: 99 })] })] }), 'view');
      expect(textOf(dialog())).toContain('99.00 USD');

      await chooseOption(dialog(), 'Version', 'Original');
      await settle();

      expect(textOf(dialog())).toContain('12.50 USD');
      expect(textOf(dialog())).not.toContain('99.00 USD');
      expect(ask).not.toHaveBeenCalled();
    });

    it('has the message, the mails and the files in tabs of their own', async () => {
      const file = quotationFile(11, { fileName: 'offer.pdf' });
      await open(quotationDetail({ mails: [quotationMail(1, { files: [file] })], files: [file] }), 'view');
      expect(textOf(tab('Mails'))).toBe('Mails 1');
      expect(textOf(tab('Files'))).toBe('Files 1');

      await go('What was asked');
      expect(textOf(dialog())).toContain('Please quote for the items in the attached sheet.');
      await go('Mails');
      await press('Download offer.pdf');
      expect(saveFile).toHaveBeenCalledWith('/files/5/11', 'offer.pdf');
      await go('Files');
      expect(textOf(dialog())).toContain('Came by mail');
    });

    it('says why a file could not be downloaded', async () => {
      saveFile.mockRejectedValue(new ApiError(404, 'supplier_quotation.not_found', 'It is no longer there.'));
      const file = quotationFile(11, { fileName: 'offer.pdf' });
      await open(quotationDetail({ mails: [quotationMail(1, { files: [file] })], files: [file] }), 'view');
      await go('Mails');

      await press('Download offer.pdf');

      expect(alerts()[0]).toContain('offer.pdf could not be downloaded: It is no longer there.');
    });

    it('offers a person who may only look nothing to change', async () => {
      allowed = (code) => code === OPERATIONS_PERMISSIONS.supplierQuotation.view;
      await open(quotationDetail({ canReviseAndSend: false }), 'edit');

      expect(has('Mark as checked')).toBe(false);
      expect(has('New revision')).toBe(false);
      expect(alerts()).toEqual(['You can look at this quotation. You may not change it.']);
      expect(dialog().querySelector('a')).toBeNull();
      expect(dialog().querySelector('input[aria-label^="Unit price"]')).toBeNull();
    });

    it('says that a deleted one cannot be changed', async () => {
      await open(quotationDetail({ isDeleted: true }), 'edit');

      expect(alerts()).toEqual(['This quotation is deleted, so it cannot be changed.']);
      expect(textOf(dialog())).toContain('Deleted');
      expect(has('New revision')).toBe(false);
    });
  });

  describe('a new one', () => {
    const choose = async (rfq = 'RFQ-26-00001', supplier = 'Example Supplies LLC') => {
      await chooseFromLookup(dialog(), 'RFQ', 'rfq', rfq);
      await settle();
      await chooseFromLookup(dialog(), 'Supplier', 's', supplier);
      await settle();
    };

    it('starts from the RFQ and the supplier, one after the other, and then shows what was asked', async () => {
      await open(null);
      expect(textOf(dialog())).toContain('The quotation number is given when you save.');
      expect(fieldByLabel(dialog(), 'Supplier').disabled).toBe(true);
      expect(dialog().querySelector('[role="tab"]')).toBeNull();
      await expectNoAxeViolations(dialog());

      await choose();

      expect(api.supplierChoices).toHaveBeenCalledWith({ search: 's' }, 7);
      expect(api.draft).toHaveBeenCalledExactlyOnceWith(7, 3);
      expect(textOf(dialog())).toContain('Pump 1');
      expect([...dialog().querySelectorAll('[role="tab"]')].map((each) => textOf(each))).toEqual(['Quotation', 'Files']);
      await expectNoAxeViolations(dialog());
    });

    it('is saved with the items that were answered, by the line of the RFQ', async () => {
      api.create.mockReturnValue(of(quotationDetail({ number: 'SQ-26-00009' })));
      const { closed } = await open(null);
      await choose();
      typeInto(fieldByLabel(dialog(), 'Supplier\'s quotation number'), ' Q-77 ');
      typeInto(fieldNamed(dialog(), 'Unit price of item 2'), '1,250.50');
      typeInto(fieldNamed(dialog(), 'Delivery days of item 2'), '14');
      await settle();

      await press('Save');

      await vi.waitFor(() => expect(closed).toHaveBeenCalled());
      expect(api.create).toHaveBeenCalledExactlyOnceWith({
        rfqId: 7,
        supplierId: 3,
        supplierReference: 'Q-77',
        validUntil: null,
        remarks: null,
        lines: [{ rfqLineId: 102, unitPrice: 1250.5, currency: 'USD', deliveryDays: 14, countryOfOrigin: null, offeredManufacturer: null, offeredPartNumber: null, remarks: null }],
        fileIds: [],
      });
      expect(toasts()).toContain('SQ-26-00009 added.');
    });

    it('asks for the RFQ and the supplier before it is saved', async () => {
      await open(null);

      await press('Save');

      expect(fieldByLabel(dialog(), 'RFQ').getAttribute('aria-invalid')).toBe('true');
      expect(api.create).not.toHaveBeenCalled();
    });

    it('leads to the quotation the supplier already has, and does not save another', async () => {
      api.draft.mockReturnValue(of(quotationDraft({ existingId: 12, existingNumber: 'SQ-26-00004' })));
      const { ref } = await open(null);
      await choose();

      expect(alerts()[0]).toContain('SED-S003 · Example Supplies LLC already has a quotation for RFQ-26-00001.');
      expect(dialog().querySelector('a')?.getAttribute('href')).toBe('/?view=12');
      expect(textOf(dialog())).toContain('This supplier already has SQ-26-00004 for RFQ-26-00001.');
      expect(dialog().querySelector('[role="tab"]')).toBeNull();
      // Following the link loses nothing, so nothing is asked.
      expect(ref.dirty()).toBe(false);

      await press('Save');
      expect(api.create).not.toHaveBeenCalled();
    });

    it('says why what was asked could not be read, and reads it again', async () => {
      api.draft.mockReturnValueOnce(refusal(500, 'internal_error', 'Something went wrong on our side.'));
      await open(null);
      await choose();
      expect(alerts()[0]).toContain('What the supplier was asked could not be read');
      expect(alerts()[0]).toContain('Something went wrong on our side.');

      await press('Save');
      expect(textOf(dialog())).toContain('there is nothing to save yet. Try again.');

      await press('Try again');
      expect(textOf(dialog())).toContain('Pump 1');
      expect(api.draft).toHaveBeenCalledTimes(2);
    });

    it('keeps what was typed when only the supplier was the wrong one, and not when it is another RFQ', async () => {
      await open(null);
      await choose();
      typeInto(fieldNamed(dialog(), 'Unit price of item 1'), '5');
      await settle();

      api.draft.mockReturnValue(of(quotationDraft({ supplierId: 8, supplierCode: 'SED-S008', supplierName: 'Sample Trading FZE' })));
      await chooseFromLookup(dialog(), 'Supplier', 'sam', 'Sample Trading FZE');
      await settle();
      expect(fieldNamed(dialog(), 'Unit price of item 1').value).toBe('5');

      api.draft.mockReturnValue(of(quotationDraft({ rfqId: 8, rfqNumber: 'RFQ-26-00002' })));
      await chooseFromLookup(dialog(), 'RFQ', 'rfq-26', 'RFQ-26-00002');
      await settle();
      // Other suppliers were asked for it.
      expect(fieldByLabel(dialog(), 'Supplier').value).toBe('');
      await chooseFromLookup(dialog(), 'Supplier', 'exa', 'Example Supplies LLC');
      await settle();
      expect(fieldNamed(dialog(), 'Unit price of item 1').value).toBe('');
    });
  });

  describe('answers', () => {
    it('are saved for the version that is shown: only the items that were changed, and the files only when they were', async () => {
      api.saveAnswers.mockReturnValue(of(quotationDetail()));
      const { closed } = await open(quotationDetail({ versions: [quotationVersion(0), quotationVersion(1, { lines: [pricedLine(1), pricedLine(2)] })] }));
      typeInto(fieldNamed(dialog(), 'Unit price of item 2'), '7.25');
      await settle();

      await press('Save');

      await vi.waitFor(() => expect(closed).toHaveBeenCalled());
      expect(api.saveAnswers).toHaveBeenCalledExactlyOnceWith(5, {
        versionNumber: 1,
        rowVersion: 51,
        supplierReference: null,
        validUntil: null,
        remarks: null,
        lines: [{ number: 2, unitPrice: 7.25, currency: 'USD', deliveryDays: 30, countryOfOrigin: null, offeredManufacturer: null, offeredPartNumber: null, remarks: null }],
        fileIds: null,
      });
      expect(toasts()).toContain('SQ-26-00001 saved.');
    });

    it('are not sent when nothing was changed', async () => {
      const { closed } = await open(quotationDetail());

      await press('Save');

      await vi.waitFor(() => expect(closed).toHaveBeenCalled());
      expect(api.saveAnswers).not.toHaveBeenCalled();
    });

    it('go with the files a person attached or took away', async () => {
      const own = quotationFile(21, { fileName: 'notes.pdf', kind: 'person' });
      api.saveAnswers.mockReturnValue(of(quotationDetail()));
      await open(quotationDetail({ files: [own] }));
      await go('Files');

      await press('Remove, notes.pdf');
      await press('Save');

      expect(api.saveAnswers).toHaveBeenCalledWith(5, expect.objectContaining({ lines: null, fileIds: [] }));
    });

    it('say beside the field what the server refused, and above what has no field', async () => {
      api.saveAnswers.mockReturnValue(refusal(400, 'validation', 'One or more fields are not right.', { 'lines[0].unitPrice': ['A price has at most four decimals.'], 'lines[0].remarks': ['It is too long.'] }));
      const { closed } = await open(quotationDetail());
      await go('Mails');
      await go('Quotation');
      typeInto(fieldNamed(dialog(), 'Unit price of item 2'), '7');
      await settle();

      await press('Save');

      expect(wordsUnder(fieldNamed(dialog(), 'Unit price of item 2'))).toContain('A price has at most four decimals.');
      expect(textOf(dialog())).toContain('Item 2: It is too long.');
      expect(closed).not.toHaveBeenCalled();
    });

    it('are shown where they are wrong when Save is pressed on another tab', async () => {
      await open(quotationDetail());
      typeInto(fieldNamed(dialog(), 'Unit price of item 1'), 'a lot');
      await go('Files');

      await press('Save');

      expect(shownTab()).toContain('Quotation');
      expect(api.saveAnswers).not.toHaveBeenCalled();
    });

    it('stay as they are once there is a later version, and that is said', async () => {
      await open(quotationDetail({ versions: [quotationVersion(0, { canAnswer: false, isAnswered: true, lines: [pricedLine(1)] }), quotationVersion(1)] }));
      expect(fieldNamed(dialog(), 'Unit price of item 1').value).toBe('');

      await chooseOption(dialog(), 'Version', 'Original');
      await settle();

      expect(alerts()).toEqual(['Original already has prices, and there is a later version, so it stays as it is.']);
      expect(dialog().querySelector('input[aria-label^="Unit price"]')).toBeNull();
    });

    it('that are not saved are asked about before another version is shown', async () => {
      await open(quotationDetail({ versions: [quotationVersion(0), quotationVersion(1)] }));
      typeInto(fieldNamed(dialog(), 'Unit price of item 1'), '5');
      await settle();

      ask.mockResolvedValueOnce(false);
      await chooseOption(dialog(), 'Version', 'Original');
      await settle();
      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ message: 'What you changed in Revision 1 is not saved. It is lost when you look at another version.' }));
      expect(fieldNamed(dialog(), 'Unit price of item 1').value).toBe('5');
      expect(textOf(dialog().querySelector('erp-select[label="Version"], erp-select') as HTMLElement)).toContain('Revision 1');

      await chooseOption(dialog(), 'Version', 'Original');
      await settle();
      expect(fieldNamed(dialog(), 'Unit price of item 1').value).toBe('');
      expect(textOf(dialog().querySelector('erp-select') as HTMLElement)).toContain('Original');
    });

    it('say where the prices are from, and what has to be looked at', async () => {
      await open(
        quotationDetail({
          files: [answeredSheet(12)],
          versions: [quotationVersion(0, { lines: [pricedLine(1)], pricesFromFileId: 12, answeredAt: '2026-12-15T09:00:00+00:00', notes: [{ code: 'price_unreadable', message: 'Item 2: "2.500,00" could not be read as a price.' }] })],
        }),
      );

      expect(textOf(dialog())).toContain('The prices were read from sheet-12.xlsx on 15 Dec 2026');
      expect(alerts().join()).toContain('Item 2: "2.500,00" could not be read as a price.');
    });

    it('say who touched them last, with the time of that, and not as if the person had read them out of the file then', async () => {
      await open(
        quotationDetail({
          files: [answeredSheet(12)],
          versions: [quotationVersion(0, { lines: [pricedLine(1)], pricesFromFileId: 12, answeredAt: '2026-12-15T09:00:00+00:00', answeredByName: 'Ada Lovelace' })],
        }),
      );

      expect(textOf(dialog())).toContain('The prices were read from sheet-12.xlsx. Last changed by Ada Lovelace on 15 Dec 2026');
    });
  });

  describe('marking as checked', () => {
    it('is offered while it is new, and shows what the server answers', async () => {
      api.check.mockReturnValue(of(quotationDetail({ status: 'checked', checkedAt: '2026-12-15T10:00:00+00:00', checkedByName: 'Ada Lovelace' })));
      const { saved } = await open(quotationDetail(), 'view');

      await press('Mark as checked');

      expect(api.check).toHaveBeenCalledExactlyOnceWith(5);
      expect(toasts()).toContain('Marked as checked.');
      expect(has('Mark as checked')).toBe(false);
      expect(textOf(dialog())).toContain('15 Dec 2026');
      expect(saved).toHaveBeenCalledWith(expect.objectContaining({ status: 'checked' }));
    });

    it('saves what was typed first, and does not go on when that is refused', async () => {
      api.saveAnswers.mockReturnValueOnce(of(quotationDetail({ versions: [quotationVersion(0, { lines: [pricedLine(1), quotationLine(2)] })] })));
      api.check.mockReturnValue(of(quotationDetail({ status: 'checked' })));
      await open(quotationDetail());
      typeInto(fieldNamed(dialog(), 'Unit price of item 1'), '12.5');
      await settle();

      await press('Mark as checked');
      expect(api.saveAnswers).toHaveBeenCalledTimes(1);
      expect(api.check).toHaveBeenCalledTimes(1);
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(dialogs()).toBe(0));

      api.check.mockClear();
      api.saveAnswers.mockReturnValueOnce(refusal(409, 'conflict.stale_record', 'x'));
      await open(quotationDetail());
      typeInto(fieldNamed(dialog(), 'Unit price of item 1'), '12.5');
      await settle();
      await press('Mark as checked');
      expect(api.check).not.toHaveBeenCalled();
      // What was typed is still there: it is the person's, and they may want to copy it.
      expect(fieldNamed(dialog(), 'Unit price of item 1').value).toBe('12.5');
    });

    it('says why it was refused, and shows the quotation as it is now when it has moved on', async () => {
      api.check.mockReturnValue(refusal(409, 'conflict.stale_record', 'x'));
      api.get.mockReturnValue(of(quotationDetail({ status: 'revision_asked', versions: [quotationVersion(0), waitingRevision(1)] })));
      await open(quotationDetail(), 'view');

      await press('Mark as checked');

      expect(alerts()[0]).toContain('Somebody else changed this quotation after you opened it. It is shown as it is now.');
      expect(textOf(dialog())).toContain('Revision asked');
    });
  });

  describe('one whose supplier is not known', () => {
    it('opens on its mails, and asks which supplier it is from', async () => {
      await open(unknownSupplier(), 'view');

      expect(shownTab()).toBe('Mails 1');
      expect(alerts()[0]).toContain('Which supplier is this from?');
      expect(textOf(dialog())).toContain('To be chosen');
      expect(has('New revision')).toBe(false);
      expect(has('The sheet of Original')).toBe(false);
      // What it was asked is not known, so nothing is said of it, and there is nothing to answer.
      expect([...dialog().querySelectorAll('[role="tab"]')].map((tab) => textOf(tab))).toEqual(['Mails 1', 'Files']);
      expect(textOf(dialog())).not.toContain('Not sent from here');
      expect(has('Edit')).toBe(false);
      await expectNoAxeViolations(dialog());
    });

    it('shows itself with the supplier that is chosen', async () => {
      api.chooseSupplier.mockReturnValue(of(quotationDetail()));
      const { saved } = await open(unknownSupplier(), 'view');

      await press('Choose the supplier');
      await vi.waitFor(() => expect(top().querySelector('erp-quotation-supplier-dialog')).toBeInstanceOf(HTMLElement));
      await chooseFromLookup(top(), 'Supplier', 'exa', 'Example Supplies LLC');
      await press('Choose', top);
      await vi.waitFor(() => expect(dialogs()).toBe(1));
      await settle();

      expect(toasts()).toContain('SQ-26-00001 is from SED-S003 · Example Supplies LLC.');
      expect(shownTab()).toBe('Quotation');
      expect([...dialog().querySelectorAll('[role="tab"]')].map((tab) => textOf(tab))).toEqual(['Quotation', 'What was asked', 'Mails', 'Files']);
      expect(has('Edit')).toBe(true);
      expect(textOf(dialog())).not.toContain('Which supplier is this from?');
      expect(saved).toHaveBeenCalled();
    });

    it('goes to the quotation the mails moved to', async () => {
      api.chooseSupplier.mockReturnValue(of(quotationDetail({ id: 6, number: 'SQ-26-00002' })));
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
      await open(unknownSupplier(), 'view');

      await press('Choose the supplier');
      await vi.waitFor(() => expect(top().querySelector('erp-quotation-supplier-dialog')).toBeInstanceOf(HTMLElement));
      await chooseFromLookup(top(), 'Supplier', 'exa', 'Example Supplies LLC');
      await press('Choose', top);
      await vi.waitFor(() => expect(navigate).toHaveBeenCalled());

      expect(navigate.mock.calls[0][1]).toEqual(expect.objectContaining({ queryParams: { view: 6, edit: null }, replaceUrl: true }));
      expect(toasts()).toContain('The mails are in SQ-26-00002 now, the quotation of SED-S003 · Example Supplies LLC. SQ-26-00001 is gone.');
    });
  });

  describe('the prices of a sheet', () => {
    const withSheet = (versions = [quotationVersion(0)]) => {
      const file = answeredSheet(12);
      return quotationDetail({ versions, mails: [quotationMail(1, { files: [file] })], files: [file] });
    };

    it('are put into the version the sheet was made for, without a question while that has none', async () => {
      api.usePrices.mockReturnValue(of(withSheet([quotationVersion(0, { lines: [pricedLine(1), pricedLine(2)] })])));
      await open(withSheet(), 'view');
      await go('Mails');

      await press('Use the prices of sheet-12.xlsx');

      expect(ask).not.toHaveBeenCalled();
      expect(api.usePrices).toHaveBeenCalledExactlyOnceWith(5, 12, { asNewRevision: false, rowVersion: 50 });
      expect(toasts()).toContain('The prices are in Original.');
      expect(shownTab()).toBe('Quotation');
      expect(textOf(dialog())).toContain('12.50 USD');
    });

    it('only take the place of others after a yes', async () => {
      ask.mockResolvedValue(false);
      await open(withSheet([quotationVersion(0, { lines: [pricedLine(1)] })]), 'view');
      await go('Mails');

      await press('Use the prices of sheet-12.xlsx');

      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Replace the prices of Original?', confirmLabel: 'Use these prices' }));
      expect(api.usePrices).not.toHaveBeenCalled();
    });

    it('only take the place of prices that were just typed after a yes, and go with the version that was saved then', async () => {
      const priced = withSheet([quotationVersion(0, { lines: [pricedLine(1)], rowVersion: 61 })]);
      api.saveAnswers.mockReturnValue(of(priced));
      api.usePrices.mockReturnValue(of(priced));
      await open(withSheet());
      typeInto(fieldNamed(dialog(), 'Unit price of item 1'), '5');
      await settle();
      await go('Mails');

      await press('Use the prices of sheet-12.xlsx');

      expect(ask).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ title: 'Replace the prices of Original?' }));
      expect(api.usePrices).toHaveBeenCalledExactlyOnceWith(5, 12, { asNewRevision: false, rowVersion: 61 });
    });

    it('are not put over what somebody else put in meanwhile: the quotation is shown as it is now', async () => {
      api.usePrices.mockReturnValue(refusal(409, 'conflict.stale_record', 'The record was changed by someone else.'));
      api.get.mockReturnValue(of(withSheet([quotationVersion(0, { lines: [pricedLine(1)], rowVersion: 61 })])));
      await open(withSheet(), 'view');
      await go('Mails');

      await press('Use the prices of sheet-12.xlsx');

      expect(alerts()[0]).toContain('Somebody else changed this quotation after you opened it. It is shown as it is now.');
      await go('Quotation');
      expect(textOf(dialog())).toContain('12.50 USD');
    });

    it('are kept as a revision of their own after a yes', async () => {
      api.usePrices.mockReturnValue(of(withSheet([quotationVersion(0, { lines: [pricedLine(1)] }), quotationVersion(1, { sending: 'recorded', lines: [pricedLine(1, { unitPrice: 9 })] })])));
      await open(withSheet([quotationVersion(0, { lines: [pricedLine(1)] })]), 'view');
      await go('Mails');

      await press('Record the prices of sheet-12.xlsx as a new revision');

      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Record these prices as Revision 1?', message: expect.stringContaining('Nothing is sent to the supplier.') as string }));
      expect(api.usePrices).toHaveBeenCalledExactlyOnceWith(5, 12, { asNewRevision: true, rowVersion: 50 });
      expect(toasts()).toContain('Recorded as Revision 1.');
      expect(textOf(dialog())).toContain('9.00 USD');
    });

    it('say why they could not be used, where the person is', async () => {
      api.usePrices.mockReturnValue(refusal(422, 'supplier_quotation.no_prices', 'There is no price in this sheet.'));
      await open(withSheet(), 'view');
      await go('Mails');

      await press('Use the prices of sheet-12.xlsx');

      expect(alerts()[0]).toContain('There is no price in this sheet.');
      expect(shownTab()).toBe('Mails 1');
    });
  });

  describe('the sheet', () => {
    const chooseFormat = async (format: string) => {
      await press('The sheet of Original');
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="menuitem"]').length).toBe(2));
      ([...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((item) => textOf(item) === format) as HTMLElement).click();
      await settle();
    };

    it('is saved in the kind that is chosen', async () => {
      await open(quotationDetail(), 'view');

      await chooseFormat('PDF');

      expect(downloadFile).toHaveBeenCalledWith('/sheets/5/0', 'RFQ-26-00001 Original.pdf', { format: 'pdf' });
      expect(toasts()).toContain('The sheet was saved as RFQ-26-00001 Original.pdf.');
    });

    it('says why it could not be made', async () => {
      downloadFile.mockRejectedValue(new ApiError(500, 'internal_error', 'Something went wrong on our side.'));
      await open(quotationDetail(), 'view');

      await chooseFormat('PDF');

      expect(alerts()[0]).toContain('Something went wrong on our side.');
    });
  });

  describe('a new revision', () => {
    const made = (quotationId: number, supplier: readonly [string, string], toBeSent = true): MadeRevision => ({
      quotationId,
      quotationNumber: `SQ-26-0000${quotationId}`,
      supplierId: quotationId,
      supplierCode: supplier[0],
      supplierName: supplier[1],
      number: 1,
      toBeSent,
      warningCount: 0,
    });
    const own = made(5, ['SED-S003', 'Example Supplies LLC']);
    const other = made(6, ['SED-S008', 'Sample Trading FZE']);
    const waiting = quotationDetail({ versions: [quotationVersion(0), waitingRevision(1)] });
    const sent = quotationDetail({ status: 'revision_asked', versions: [quotationVersion(0), quotationVersion(1)] });
    const isOpen = () => vi.waitFor(() => expect(top().querySelector('erp-quotation-revision-dialog')).toBeInstanceOf(HTMLElement));
    const isShut = async () => {
      await vi.waitFor(() => expect(dialogs()).toBe(1));
      await settle();
    };

    beforeEach(() => {
      api.revisionDraft.mockReturnValue(of(revisionDraft()));
      api.addRevision.mockReturnValue(of({ made: [own], quotation: waiting }));
      api.sendRevision.mockReturnValue(of(sent));
    });

    it('is made in a window of its own, sent at once, and shown', async () => {
      const { saved } = await open(quotationDetail(), 'view');

      await press('New revision');
      await isOpen();
      expect(textOf(top())).toContain('Revision 1 of SQ-26-00001');
      await press('Send the revision', top);
      await isShut();

      expect(api.sendRevision).toHaveBeenCalledExactlyOnceWith(5, 1, false);
      expect(toasts()).toContain('Revision 1 sent to SED-S003 · Example Supplies LLC.');
      expect(textOf(dialog().querySelector('erp-select') as HTMLElement)).toContain('Revision 1');
      // One supplier needs no account of who got it.
      expect(dialog().querySelector('erp-quotation-sending')).toBeNull();
      expect(saved).toHaveBeenLastCalledWith(expect.objectContaining({ status: 'revision_asked' }));
    });

    it('saves what was typed before it starts', async () => {
      api.saveAnswers.mockReturnValue(of(quotationDetail()));
      await open(quotationDetail());
      typeInto(fieldNamed(dialog(), 'Unit price of item 1'), '5');
      await settle();

      await press('New revision');
      await isOpen();

      expect(api.saveAnswers.mock.invocationCallOrder[0]).toBeLessThan(api.revisionDraft.mock.invocationCallOrder[0]);
    });

    it('says how it went to each supplier when it goes to several, and where the one that did not go waits', async () => {
      api.addRevision.mockReturnValue(of({ made: [own, other], quotation: waiting }));
      api.sendRevision.mockReturnValueOnce(of(sent)).mockReturnValueOnce(refusal(422, 'mail.delivery_failed', 'The email could not be sent. The mailbox is full.'));
      await open(quotationDetail(), 'view');

      await press('New revision');
      await isOpen();
      await press('Send the revision', top);
      await isShut();

      expect(api.sendRevision.mock.calls.map(([id]) => id)).toEqual([5, 6]);
      const account = textOf(dialog().querySelector('erp-quotation-sending') as HTMLElement);
      expect(account).toContain('Sent to 1 of 2 suppliers');
      expect(account).toContain('The mailbox is full.');
      expect(account).toContain('It waits in SQ-26-00006.');
      await expectNoAxeViolations(dialog());
    });

    it('stops when the company\'s mailbox cannot send at all: nothing would go to anybody', async () => {
      api.addRevision.mockReturnValue(of({ made: [own, other], quotation: waiting }));
      api.sendRevision.mockReturnValue(refusal(422, 'mail.not_configured', 'The system has no mail service set up.'));
      api.get.mockReturnValue(of(waiting));
      await open(quotationDetail(), 'view');

      await press('New revision');
      await isOpen();
      await press('Send the revision', top);
      await isShut();

      expect(api.sendRevision).toHaveBeenCalledTimes(1);
      expect(textOf(dialog().querySelector('erp-quotation-sending') as HTMLElement)).toContain('Not tried: the company\'s mailbox cannot send now.');
    });

    it('says once why the mail did not go: with the version, when it was tried', async () => {
      const failed = quotationDetail({ versions: [quotationVersion(0), waitingRevision(1, { sending: 'failed', attempts: 1, lastError: 'The mailbox is full.' })] });
      api.sendRevision.mockReturnValue(refusal(422, 'mail.delivery_failed', 'The email could not be sent. The mailbox is full.'));
      api.get.mockReturnValue(of(failed));
      await open(quotationDetail(), 'view');

      await press('New revision');
      await isOpen();
      await press('Send the revision', top);
      await isShut();

      expect(alerts()).toEqual([expect.stringContaining('The last try did not go through')]);
      expect(has('Send again, Revision 1')).toBe(true);
    });

    it('says above that nobody knows whether it went, when the mail service does not answer, and that it is on its way', async () => {
      const onItsWay = quotationDetail({ versions: [quotationVersion(0), quotationVersion(1, { sending: 'sending', sentAt: null, attempts: 1, lastError: null })] });
      api.sendRevision.mockReturnValue(refusal(422, 'mail.no_answer', 'It is not known whether the email has gone. Try again in a few minutes.'));
      api.get.mockReturnValue(of(onItsWay));
      await open(quotationDetail(), 'view');

      await press('New revision');
      await isOpen();
      await press('Send the revision', top);
      await isShut();

      expect(alerts()).toEqual([expect.stringContaining('It is not known whether the email has gone.')]);
      expect(textOf(dialog())).toContain('On its way to the supplier.');
    });

    it('does not call one not sent that may have gone', async () => {
      api.addRevision.mockReturnValue(of({ made: [own, other], quotation: waiting }));
      api.sendRevision.mockReturnValueOnce(of(sent)).mockReturnValueOnce(refusal(422, 'mail.no_answer', 'It is not known whether the email has gone.'));
      await open(quotationDetail(), 'view');

      await press('New revision');
      await isOpen();
      await press('Send the revision', top);
      await isShut();

      const account = textOf(dialog().querySelector('erp-quotation-sending') as HTMLElement);
      expect(account).toContain('Not known yet');
      expect(account).toContain('Look again in SQ-26-00006.');
      expect(account).not.toContain('Not sent');
    });

    it('is only recorded without a mail', async () => {
      api.addRevision.mockReturnValue(of({ made: [{ ...own, toBeSent: false }], quotation: quotationDetail({ versions: [quotationVersion(0), quotationVersion(1, { sending: 'recorded', sentAt: null })] }) }));
      api.revisionDraft.mockReturnValue(of(revisionDraft({ canSend: false, cannotSendBecause: 'This supplier has no email address on record.' })));
      await open(quotationDetail(), 'view');

      await press('New revision');
      await isOpen();
      await press('Record the revision', top);
      await isShut();

      expect(api.sendRevision).not.toHaveBeenCalled();
      expect(toasts()).toContain('Revision 1 recorded.');
    });

    it('is not started for a person who may neither send nor keep one, and says why', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.supplierQuotation.edit;
      api.revisionDraft.mockReturnValue(of(revisionDraft({ canSend: false, cannotSendBecause: 'This supplier has no email address on record.' })));
      await open(quotationDetail(), 'view');

      await press('New revision');

      expect(dialogs()).toBe(1);
      expect(alerts()[0]).toContain('This supplier has no email address on record.');
    });

    it('says why it cannot be made now, such as while the one before waits', async () => {
      api.revisionDraft.mockReturnValue(refusal(409, 'supplier_quotation.not_sent_yet', 'Revision 1 has not been sent yet. Send it or remove it first.'));
      await open(waiting, 'view');

      await press('New revision');

      expect(alerts()[0]).toContain('Revision 1 has not been sent yet. Send it or remove it first.');
    });
  });

  describe('a revision that waits', () => {
    const waiting = quotationDetail({ versions: [quotationVersion(0), waitingRevision(1)] });

    it('is sent after a yes', async () => {
      api.sendRevision.mockReturnValue(of(quotationDetail({ versions: [quotationVersion(0), quotationVersion(1)] })));
      await open(waiting, 'view');

      await press('Send, Revision 1');

      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Send Revision 1 to SED-S003 · Example Supplies LLC?', confirmLabel: 'Send' }));
      expect(api.sendRevision).toHaveBeenCalledExactlyOnceWith(5, 1, false);
      expect(toasts()).toContain('Revision 1 sent.');
    });

    it('is not sent when the person says no, and says in the question that it names the customer', async () => {
      ask.mockResolvedValue(false);
      const names = [{ code: 'customer_named', where: 'The subject', message: 'The subject names the customer.' }];
      await open(quotationDetail({ versions: [quotationVersion(0), waitingRevision(1, { warnings: names })] }), 'view');

      await press('Send, Revision 1');

      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ message: expect.stringContaining('It names the customer: The subject names the customer.') as string, confirmLabel: 'Send as it is' }));
      expect(api.sendRevision).not.toHaveBeenCalled();

      ask.mockResolvedValue(true);
      api.sendRevision.mockReturnValue(of(waiting));
      await press('Send, Revision 1');
      expect(api.sendRevision).toHaveBeenCalledExactlyOnceWith(5, 1, true);
    });

    it('says above why it was not even tried', async () => {
      api.sendRevision.mockReturnValue(refusal(409, 'supplier_quotation.being_sent', 'Revision 1 is being sent right now.'));
      api.get.mockReturnValue(of(waiting));
      await open(waiting, 'view');

      await press('Send, Revision 1');

      expect(alerts()[0]).toContain('Revision 1 is being sent right now.');
    });

    it('is taken away after a yes, and the version before is shown', async () => {
      api.removeRevision.mockReturnValue(of({ quotationRemoved: false, quotation: quotationDetail() }));
      const { closed } = await open(waiting, 'view');

      await press('Remove Revision 1');

      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Remove Revision 1?', tone: 'danger' }));
      expect(api.removeRevision).toHaveBeenCalledExactlyOnceWith(5, 1);
      expect(toasts()).toContain('Revision 1 is removed.');
      expect(textOf(dialog())).not.toContain('Revision 1');
      expect(closed).not.toHaveBeenCalled();
    });

    it('takes the quotation with it that was only made to hold it, and closes the window', async () => {
      api.removeRevision.mockReturnValue(of({ quotationRemoved: true, quotation: null }));
      const { closed, saved } = await open(waiting, 'view');

      await press('Remove Revision 1');

      await vi.waitFor(() => expect(closed).toHaveBeenCalled());
      expect(saved).toHaveBeenCalled();
      expect(toasts()).toContain('Revision 1 is removed, and SQ-26-00001 with it: it was only made to hold the revision.');
    });
  });

  it.each(['Quotation', 'What was asked', 'Mails', 'Files'])('has nothing an accessibility check can fault: %s', async (name) => {
    const file = answeredSheet(12);
    await open(
      quotationDetail({
        mails: [quotationMail(1, { files: [file] })],
        files: [file],
        versions: [quotationVersion(0, { lines: [pricedLine(1)] }), waitingRevision(1, { lines: [pricedLine(1, { changes: ['Quantity was 4'] })], notes: [{ code: 'x', message: 'Look at item 1.' }] })],
      }),
    );
    await go(name);

    await expectNoAxeViolations(dialog());
  });
});
