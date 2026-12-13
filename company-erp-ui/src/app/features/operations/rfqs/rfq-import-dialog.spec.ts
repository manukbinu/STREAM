import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ModalService, NotificationService } from '@erp/ui';
import { Subject, lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseFiles } from '../../../../testing/images';
import { READING_MAX_MS, READING_POLL_MS, READING_TOOK_TOO_LONG, RfqImportDialog } from './rfq-import-dialog';
import type { RfqImportDetail } from './rfq-models';
import { RfqsApi } from './rfqs-api';

const reading = (overrides: Partial<RfqImportDetail> = {}): RfqImportDetail => ({
  id: 5,
  status: 'ready',
  rfqId: 77,
  reader: 'SAP RFQ form',
  needsCheck: true,
  isChecked: false,
  warnings: [],
  errorCode: null,
  errorMessage: null,
  ...overrides,
});

const pdf = () => new File(['%PDF-1.7'], 'enquiry.pdf', { type: 'application/pdf' });
const sheet = () => new File(['xlsx'], 'items.xlsx', { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });

describe('RfqImportDialog', () => {
  const customers = vi.fn();
  const upload = vi.fn();
  const startImport = vi.fn();
  const readingOf = vi.fn();
  const importOptions = vi.fn();
  let nextFileId = 11;

  beforeEach(() => {
    nextFileId = 11;
    customers.mockReset().mockReturnValue(
      of([
        { id: 11, code: 'SED-C001', name: 'Acme Energy LLC' },
        { id: 12, code: 'SED-C002', name: 'Northwind Power' },
      ]),
    );
    upload.mockReset().mockImplementation((file: File) => of({ id: nextFileId++, fileName: file.name, contentType: file.type, size: file.size }));
    startImport.mockReset().mockReturnValue(of(reading()));
    readingOf.mockReset();
    importOptions.mockReset().mockReturnValue(of({ aiReading: false }));
    TestBed.configureTestingModule({ providers: [{ provide: RfqsApi, useValue: { customers, upload, startImport, readingOf, importOptions } }] });
  });

  afterEach(async () => {
    TestBed.inject(ModalService).closeAll();
    vi.useRealTimers();
    // What is opened next must not be mistaken for the window that is going.
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
  });

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const hasText = (text: string) => textOf(dialog()).includes(text);
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const footer = () => [...dialog().querySelectorAll('footer button')].map((button) => textOf(button));

  async function open() {
    const ref = TestBed.inject(ModalService).open<RfqImportDialog, RfqImportDetail>(RfqImportDialog, { title: "Import RFQ from the customer's files", mode: 'create', size: 'auto' });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  async function fillIn(files: readonly File[] = [pdf(), sheet()]) {
    await chooseOption(dialog(), 'Customer', 'SED-C002');
    chooseFiles(dialog(), files);
    await vi.waitFor(() => expect(hasText(files[0].name)).toBe(true));
  }

  const readFiles = () => buttonByName(dialog(), 'Read files').click();
  /** Lets what is waiting on an answer that is already there run: the files are sent, and the reading started, in a few turns. */
  const pump = async () => {
    for (let turn = 0; turn < 40; turn++) {
      await Promise.resolve();
    }
  };

  describe('what it asks for', () => {
    it('asks for the customer and the customer\'s files, in words that say what they are for, and has Read files as its primary button', async () => {
      await open();

      expect(hasText("Import RFQ from the customer's files")).toBe(true);
      expect(hasText('Customer')).toBe(true);
      expect(hasText('Choose the customer\'s PDF, their Excel sheet, or both. The files are read here and nothing is sent anywhere else.')).toBe(true);
      expect(footer()).toEqual(['Cancel', 'Read files']);
    });

    it('offers the customers as "ID — name"', async () => {
      await open();
      const trigger = [...dialog().querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((candidate) => textOf(candidate.closest('erp-select') as HTMLElement).startsWith('Customer')) as HTMLButtonElement;

      trigger.click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBe(2));

      expect([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option))).toEqual(['SED-C001 — Acme Energy LLC', 'SED-C002 — Northwind Power']);
    });

    it('takes a PDF and an Excel sheet, up to two files, and nothing else', async () => {
      await open();

      const picker = dialog().querySelector('input[type="file"]') as HTMLInputElement;
      expect(picker.accept).toBe('.pdf,.xls,.xlsx');
      expect(picker.multiple).toBe(true);
      expect(hasText('Drop up to 2 files here')).toBe(true);
    });

    it('wants a customer and a file, and sends nothing without them', async () => {
      await open();

      readFiles();

      await vi.waitFor(() => expect(hasText('This field is required.')).toBe(true));
      expect(hasText('Files is required.')).toBe(true);
      expect(upload).not.toHaveBeenCalled();
      expect(startImport).not.toHaveBeenCalled();
    });
  });

  describe('reading the files', () => {
    it('sends the files, then starts the reading with their ids and the customer, and closes with the reading', async () => {
      const ref = await open();
      await fillIn();

      readFiles();
      const done = await lastValueFrom(ref.closed);

      expect(upload).toHaveBeenCalledTimes(2);
      expect((upload.mock.calls[0][0] as File).name).toBe('enquiry.pdf');
      expect((upload.mock.calls[1][0] as File).name).toBe('items.xlsx');
      expect(startImport).toHaveBeenCalledWith({ customerId: 12, fileIds: [11, 12] });
      expect(done).toEqual(reading());
      expect(toasts()).toEqual(['RFQ made from the files. Check it before you submit it.']);
    });

    it('reads one file as well as two', async () => {
      const ref = await open();
      await fillIn([sheet()]);

      readFiles();
      await lastValueFrom(ref.closed);

      expect(startImport).toHaveBeenCalledWith({ customerId: 12, fileIds: [11] });
    });

    it('closes with a reading of a layout that nobody knows, because the RFQ was made all the same, with the files and no lines', async () => {
      startImport.mockReturnValue(of(reading({ status: 'unreadable', needsCheck: false })));
      const ref = await open();
      await fillIn();

      readFiles();
      const done = await lastValueFrom(ref.closed);

      expect(done?.status).toBe('unreadable');
      expect(done?.rfqId).toBe(77);
      expect(toasts()).toEqual(['RFQ made from the files. Check it before you submit it.']);
    });

    it('says it is sending and then reading while it works, and cannot be closed meanwhile', async () => {
      const answer = new Subject<RfqImportDetail>();
      startImport.mockReturnValue(answer);
      const ref = await open();
      await fillIn();

      readFiles();

      await vi.waitFor(() => expect(hasText('Reading the files…')).toBe(true));
      expect(dialog().querySelector('[role="status"] erp-spinner')).not.toBeNull();
      answer.next(reading());
      answer.complete();
      await lastValueFrom(ref.closed);
    });

    it('asks again every two seconds while the reading is still going, and closes when it is done', async () => {
      startImport.mockReturnValue(of(reading({ status: 'reading', rfqId: null })));
      readingOf.mockReturnValueOnce(of(reading({ status: 'reading', rfqId: null }))).mockReturnValueOnce(of(reading()));
      const ref = await open();
      await fillIn();
      vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });

      readFiles();
      await pump();
      expect(startImport).toHaveBeenCalledTimes(1);
      await vi.advanceTimersByTimeAsync(READING_POLL_MS - 1);
      expect(readingOf).not.toHaveBeenCalled();
      await vi.advanceTimersByTimeAsync(1);
      await pump();
      expect(readingOf).toHaveBeenCalledTimes(1);
      expect(readingOf).toHaveBeenCalledWith(5);
      await vi.advanceTimersByTimeAsync(READING_POLL_MS);
      await pump();
      const done = await lastValueFrom(ref.closed);

      expect(readingOf).toHaveBeenCalledTimes(2);
      expect(done?.status).toBe('ready');
    });

    it('stays open with what the server said when the reading failed, and does not send the files again when tried again', async () => {
      startImport.mockReturnValueOnce(of(reading({ status: 'failed', rfqId: null, errorCode: 'rfq_import.unreadable_file', errorMessage: 'The PDF is protected by a password, so it cannot be read.' })));
      const ref = await open();
      await fillIn();
      const closed = vi.fn();
      ref.closed.subscribe(closed);

      readFiles();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain('The PDF is protected by a password, so it cannot be read.'));
      expect(closed).not.toHaveBeenCalled();
      expect(footer()).toEqual(['Cancel', 'Read files']);

      readFiles();
      await lastValueFrom(ref.closed);
      expect(upload).toHaveBeenCalledTimes(2);
      expect(startImport).toHaveBeenCalledTimes(2);
    });

    it('says something when a failed reading says nothing', async () => {
      startImport.mockReturnValue(of(reading({ status: 'failed', rfqId: null })));
      await open();
      await fillIn();

      readFiles();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain('The files could not be read.'));
    });
  });

  describe('the AI reader', () => {
    const NOTICE = 'If the layout of a file is not one the system knows, the file is sent to an AI service to be read. Files in a known layout stay on this server.';

    it('asks, before it shows anything, whether files may be sent to an AI service', async () => {
      await open();

      expect(importOptions).toHaveBeenCalledTimes(1);
    });

    it('says so before the person chooses, in an alert, where it is on, and does not claim that nothing is sent anywhere else', async () => {
      importOptions.mockReturnValue(of({ aiReading: true }));
      await open();

      const notice = [...dialog().querySelectorAll('erp-alert')].find((alert) => textOf(alert).includes(NOTICE));
      expect(notice).toBeDefined();
      expect(notice?.querySelector('[data-tone="info"]')).not.toBeNull();
      expect(hasText("Choose the customer's PDF, their Excel sheet, or both.")).toBe(true);
      expect(hasText('nothing is sent anywhere else')).toBe(false);
    });

    it('says nothing of it where it is off, and keeps saying that the files are read here', async () => {
      await open();

      expect(hasText('AI service')).toBe(false);
      expect(dialog().querySelector('erp-alert')).toBeNull();
      expect(hasText('The files are read here and nothing is sent anywhere else.')).toBe(true);
    });

    it('says nothing of it when it cannot be found out, and goes on', async () => {
      importOptions.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
      await open();

      expect(hasText('AI service')).toBe(false);
      expect(footer()).toEqual(['Cancel', 'Read files']);
    });

    it('says the AI reader is reading while a reading takes long, and asks about it every two seconds until the RFQ is made', async () => {
      startImport.mockReturnValue(of(reading({ status: 'reading', rfqId: null, reader: null })));
      readingOf.mockReturnValueOnce(of(reading({ status: 'reading', rfqId: null, reader: null }))).mockReturnValueOnce(of(reading({ reader: 'AI reader', warnings: [{ code: 'ai_read.reader', severity: 'check', message: 'The files were read by an AI reader.', line: null }] })));
      const ref = await open();
      await fillIn();
      vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'Date'] });

      readFiles();
      await pump();
      TestBed.tick();
      expect(hasText('Reading the files with the AI reader…')).toBe(true);
      expect(hasText('Sending')).toBe(false);
      await vi.advanceTimersByTimeAsync(READING_POLL_MS);
      await pump();
      TestBed.tick();
      expect(readingOf).toHaveBeenCalledTimes(1);
      expect(hasText('Reading the files with the AI reader…')).toBe(true);
      await vi.advanceTimersByTimeAsync(READING_POLL_MS);
      await pump();
      const done = await lastValueFrom(ref.closed);

      expect(readingOf).toHaveBeenCalledTimes(2);
      expect(done?.rfqId).toBe(77);
      expect(done?.reader).toBe('AI reader');
    });

    it('says plain "Reading the files…" for a reading that did not take long', async () => {
      const answer = new Subject<RfqImportDetail>();
      startImport.mockReturnValue(answer);
      const ref = await open();
      await fillIn();

      readFiles();

      await vi.waitFor(() => expect(hasText('Reading the files…')).toBe(true));
      expect(hasText('AI reader')).toBe(false);
      answer.next(reading());
      answer.complete();
      await lastValueFrom(ref.closed);
    });

    it('stops asking after five minutes, says it is taking too long, and keeps the window open to close or to try again', async () => {
      startImport.mockReturnValue(of(reading({ status: 'reading', rfqId: null, reader: null })));
      readingOf.mockReturnValue(of(reading({ status: 'reading', rfqId: null, reader: null })));
      const ref = await open();
      await fillIn();
      const closed = vi.fn();
      ref.closed.subscribe(closed);
      vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'Date'] });

      readFiles();
      await pump();
      for (let waited = 0; waited < READING_MAX_MS + READING_POLL_MS * 2; waited += READING_POLL_MS) {
        await vi.advanceTimersByTimeAsync(READING_POLL_MS);
        await pump();
      }
      vi.useRealTimers();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain(READING_TOOK_TOO_LONG));
      expect(READING_TOOK_TOO_LONG).toContain('import the files again');
      expect(readingOf.mock.calls.length).toBeGreaterThanOrEqual(READING_MAX_MS / READING_POLL_MS - 1);
      expect(readingOf.mock.calls.length).toBeLessThanOrEqual(READING_MAX_MS / READING_POLL_MS + 1);
      expect(closed).not.toHaveBeenCalled();
      expect(footer()).toEqual(['Cancel', 'Read files']);
      expect(hasText('Reading the files with the AI reader…')).toBe(false);
    });

    it.each([
      ['rfq_ai.refused', 'The AI reader would not read these files.'],
      ['rfq_ai.unavailable', 'The AI reader is not available now. Try again in a while.'],
      ['rfq_ai.too_large', 'These files are too large for the AI reader to read.'],
      ['rfq_ai.timeout', 'The AI reader took too long. Try again.'],
      ['rfq_ai.incomplete', 'The AI reader could not read all of the files.'],
      ['rfq_ai.gave_up', 'The AI reader gave up on these files.'],
      ['ai_read.unusable', 'The AI reader gave an answer that could not be used.'],
      ['rfq_import.reading_lost', 'The reading was lost. Import the files again.'],
    ])('shows what the server said for %s, and keeps the window open', async (errorCode, errorMessage) => {
      startImport.mockReturnValue(of(reading({ status: 'reading', rfqId: null })));
      readingOf.mockReturnValue(of(reading({ status: 'failed', rfqId: null, errorCode, errorMessage })));
      const ref = await open();
      await fillIn();
      const closed = vi.fn();
      ref.closed.subscribe(closed);
      vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'Date'] });

      readFiles();
      await pump();
      await vi.advanceTimersByTimeAsync(READING_POLL_MS);
      await pump();
      vi.useRealTimers();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain(errorMessage));
      expect(closed).not.toHaveBeenCalled();
      expect(footer()).toEqual(['Cancel', 'Read files']);
    });

    it('has no accessibility violations with the notice, and while the AI reader is reading', async () => {
      importOptions.mockReturnValue(of({ aiReading: true }));
      const answer = new Subject<RfqImportDetail>();
      startImport.mockReturnValue(answer);
      await open();
      await fillIn();
      await expectNoAxeViolations(dialog());

      readFiles();
      await vi.waitFor(() => expect(hasText('Reading the files…')).toBe(true));
      await expectNoAxeViolations(dialog());
      answer.next(reading());
      answer.complete();
    });
  });

  describe('when the server refuses', () => {
    it('puts what is about the customer beside the customer and what is about the files beside the files', async () => {
      startImport.mockReturnValue(
        throwError(() => new HttpErrorResponse({ status: 400, error: { code: 'validation_failed', errors: { customerId: ['Choose the customer the RFQ is from.'], fileIds: ['Choose the file to read: the customer\'s PDF, their Excel sheet, or both.'] } } })),
      );
      await open();
      await fillIn();

      readFiles();

      await vi.waitFor(() => expect(hasText('Choose the customer the RFQ is from.')).toBe(true));
      expect(hasText("Choose the file to read: the customer's PDF, their Excel sheet, or both.")).toBe(true);
      // Both are beside their fields, so nothing is said above the form.
      expect(dialog().querySelector('form > erp-alert')).toBeNull();
    });

    it('says what the server said when a file is too large, or damaged, or takes too long', async () => {
      startImport.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { code: 'rfq_import.file_too_slow', detail: 'The file took too long to read. Try a smaller one.' } })));
      await open();
      await fillIn();

      readFiles();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain('The file took too long to read. Try a smaller one.'));
    });

    it('says why a file was not taken beside the files, with its name, and starts no reading', async () => {
      upload.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 400, error: { code: 'rfq_file.unsupported_type', detail: 'Only a PDF or an Excel sheet can be attached to an RFQ.' } })));
      await open();
      await fillIn();

      readFiles();

      await vi.waitFor(() => expect(hasText('enquiry.pdf: Only a PDF or an Excel sheet can be attached to an RFQ.')).toBe(true));
      expect(startImport).not.toHaveBeenCalled();
    });

    it('says when the reading cannot be asked about', async () => {
      startImport.mockReturnValue(of(reading({ status: 'reading', rfqId: null })));
      readingOf.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500, error: { code: 'internal_error', detail: 'Something went wrong on our side.' } })));
      await open();
      await fillIn();
      vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });

      readFiles();
      await pump();
      expect(startImport).toHaveBeenCalledTimes(1);
      await vi.advanceTimersByTimeAsync(READING_POLL_MS);
      await pump();
      vi.useRealTimers();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain('Something went wrong on our side.'));
    });
  });

  it('has no accessibility violations', async () => {
    await open();
    await fillIn();

    await expectNoAxeViolations(dialog());
  });
});
