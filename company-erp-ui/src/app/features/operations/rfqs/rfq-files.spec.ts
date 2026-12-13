import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FileDownloads } from '@erp/core';
import { NotificationService, formatBytes } from '@erp/ui';
import { of, throwError, type Observable } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { chooseFile } from '../../../../testing/images';
import { buttonByName, textOf } from '../../../../testing/dom';
import { RfqFiles, fileKind } from './rfq-files';
import { MAX_FILES, type RfqFile } from './rfq-models';

const PDF: RfqFile = { id: 9, fileName: 'enquiry.pdf', contentType: 'application/pdf', size: 2048 };
const SHEET: RfqFile = { id: 10, fileName: 'items.xlsx', contentType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', size: 52_000 };
const NOTE = "The customer's Excel or PDF of this RFQ. Reading them to fill in the lines comes in a later step.";

describe('fileKind', () => {
  it('calls a PDF a PDF, and the two kinds of spreadsheet Excel', () => {
    expect(fileKind('application/pdf')).toBe('PDF');
    expect(fileKind('application/vnd.ms-excel')).toBe('Excel');
    expect(fileKind(SHEET.contentType)).toBe('Excel');
  });

  it('says what it is for anything else', () => {
    expect(fileKind('text/plain')).toBe('text/plain');
  });
});

describe('RfqFiles', () => {
  const upload = vi.fn<(file: File) => Observable<RfqFile>>();
  const save = vi.fn();

  beforeEach(() => {
    upload.mockReset().mockReturnValue(of({ id: 11, fileName: 'new.pdf', contentType: 'application/pdf', size: 8 }));
    save.mockReset().mockResolvedValue(undefined);
    TestBed.configureTestingModule({ providers: [{ provide: FileDownloads, useValue: { save } }] });
  });

  function render(files: readonly RfqFile[] = [], options: { editable?: boolean; saved?: readonly RfqFile[]; fileUrl?: ((fileId: number) => string) | null } = {}) {
    const fixture = TestBed.createComponent(RfqFiles);
    fixture.componentRef.setInput('files', files);
    fixture.componentRef.setInput('editable', options.editable ?? true);
    fixture.componentRef.setInput('saved', options.saved ?? []);
    fixture.componentRef.setInput('fileUrl', options.fileUrl ?? null);
    fixture.componentRef.setInput('upload', upload);
    const changed = vi.fn();
    fixture.componentInstance.filesChange.subscribe(changed);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement, changed };
  }

  const url = (fileId: number) => `/api/v1/operations/rfqs/7/files/${fileId}`;
  const rows = (element: HTMLElement) => [...element.querySelectorAll<HTMLElement>('tbody tr')];
  const pick = (element: HTMLElement, file: File) => chooseFile(element, file);
  const pdf = (name = 'new.pdf') => new File(['%PDF-1.7'], name, { type: 'application/pdf' });

  describe('the table', () => {
    it('says there are no files, and what to attach', () => {
      const { element } = render();

      expect(textOf(element)).toContain('No files yet');
      expect(textOf(element)).toContain("Attach the customer's PDF or Excel sheet of this RFQ.");
    });

    it('lists each file with its name, its kind and its size in words', () => {
      const { element } = render([PDF, SHEET]);

      expect([...element.querySelectorAll('thead th')].map((head) => textOf(head))).toEqual(['File', 'Type', 'Size', 'Actions']);
      expect(rows(element).map((row) => [...row.querySelectorAll('th, td')].map((cell) => textOf(cell)).slice(0, 3))).toEqual([
        ['enquiry.pdf', 'PDF', formatBytes(2048)],
        ['items.xlsx', 'Excel', formatBytes(52_000)],
      ]);
    });

    it('says what the files are for, and that reading them is a later step', () => {
      const { element } = render();

      expect(textOf(element)).toContain(NOTE);
    });
  });

  describe('adding a file', () => {
    it('takes a PDF or an Excel sheet and nothing else', () => {
      const { element } = render();

      const picker = element.querySelector('input[type="file"]') as HTMLInputElement;
      expect(picker.accept).toBe('.pdf,.xls,.xlsx');
    });

    it('sends a file at once, adds what the server answers to the files, and is free for the next', async () => {
      const { element, changed } = render([PDF]);

      pick(element, pdf());

      await vi.waitFor(() => expect(changed).toHaveBeenCalled());
      expect(upload).toHaveBeenCalledOnce();
      expect((upload.mock.calls[0][0] as File).name).toBe('new.pdf');
      expect(changed).toHaveBeenCalledWith([PDF, { id: 11, fileName: 'new.pdf', contentType: 'application/pdf', size: 8 }]);
      await vi.waitFor(() => expect(textOf(element)).not.toContain('new.pdf'));
    });

    it('says what the server said when it will not take it, and adds nothing', async () => {
      upload.mockReturnValue(
        throwError(() => new HttpErrorResponse({ status: 400, error: { code: 'rfq_file.unsupported_type', detail: 'Only a PDF or an Excel sheet can be attached to an RFQ.' } })),
      );
      const { element, changed } = render();

      pick(element, pdf('fake.pdf'));

      await vi.waitFor(() => expect(textOf(element)).toContain('Only a PDF or an Excel sheet can be attached to an RFQ.'));
      expect(changed).not.toHaveBeenCalled();
    });

    it.each([
      ['rfq_file.too_large', 'The file is larger than 10 MB.'],
      ['rfq_file.empty', 'The file is empty.'],
      ['rfq_file.unreadable', 'The file could not be read.'],
    ])('says why the server said %s', async (code, detail) => {
      upload.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { code, detail } })));
      const { element } = render();

      pick(element, pdf());

      await vi.waitFor(() => expect(textOf(element)).toContain(detail));
    });

    it('can try another file after one was refused, and forgets what it said about the first', async () => {
      upload.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 400, error: { code: 'rfq_file.unreadable', detail: 'The file could not be read.' } })));
      const { element, changed } = render();
      pick(element, pdf('first.pdf'));
      await vi.waitFor(() => expect(textOf(element)).toContain('The file could not be read.'));

      pick(element, pdf('second.pdf'));

      await vi.waitFor(() => expect(changed).toHaveBeenCalled());
      expect(textOf(element)).not.toContain('The file could not be read.');
    });

    it('does not send what the browser can see is not a PDF or an Excel sheet', async () => {
      const { element, changed } = render();

      pick(element, new File(['hello'], 'notes.txt', { type: 'text/plain' }));

      await vi.waitFor(() => expect(textOf(element)).toContain('notes.txt is not a kind of file that can be attached.'));
      expect(upload).not.toHaveBeenCalled();
      expect(changed).not.toHaveBeenCalled();
    });

    it('does not send an empty file', async () => {
      const { element } = render();

      pick(element, new File([], 'empty.pdf', { type: 'application/pdf' }));

      await vi.waitFor(() => expect(textOf(element)).toContain('empty.pdf is empty.'));
      expect(upload).not.toHaveBeenCalled();
    });

    it(`takes no more than ${MAX_FILES} files, and says so`, () => {
      const files = Array.from({ length: MAX_FILES }, (_, index) => ({ ...PDF, id: index + 1, fileName: `file-${index + 1}.pdf` }));
      const { element } = render(files);

      expect(textOf(element)).toContain(`An RFQ can have at most ${MAX_FILES} files.`);
      expect((element.querySelector('input[type="file"]') as HTMLInputElement).disabled).toBe(true);
    });
  });

  describe('taking a file away, and reading one back', () => {
    it('removes a file from the ones that are sent with the RFQ', () => {
      const { element, changed } = render([PDF, SHEET]);

      buttonByName(element, 'Remove, enquiry.pdf').click();

      expect(changed).toHaveBeenCalledWith([SHEET]);
    });

    it('downloads a file that the RFQ has saved, under its own name', async () => {
      const { element } = render([PDF], { saved: [PDF], fileUrl: url });

      buttonByName(element, 'Download, enquiry.pdf').click();

      await vi.waitFor(() => expect(save).toHaveBeenCalledWith('/api/v1/operations/rfqs/7/files/9', 'enquiry.pdf'));
    });

    it('does not offer to download a file that was only just sent: it belongs to nobody until the RFQ is saved', () => {
      const { element } = render([PDF, SHEET], { saved: [PDF], fileUrl: url });

      expect(() => buttonByName(element, 'Download, enquiry.pdf')).not.toThrow();
      expect(() => buttonByName(element, 'Download, items.xlsx')).toThrow();
      expect(() => buttonByName(element, 'Remove, items.xlsx')).not.toThrow();
    });

    it('offers no download at all for an RFQ that has not been saved', () => {
      const { element } = render([PDF], { saved: [], fileUrl: null });

      expect(() => buttonByName(element, 'Download, enquiry.pdf')).toThrow();
    });

    it('says so when the file cannot be fetched', async () => {
      save.mockRejectedValue(new Error('offline'));
      const { element } = render([PDF], { saved: [PDF], fileUrl: url });

      buttonByName(element, 'Download, enquiry.pdf').click();

      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('The file could not be downloaded. Try again.'));
    });
  });

  describe('when it is only being looked at', () => {
    it('has no way to add or remove, and still reads the files back', () => {
      const { element } = render([PDF], { editable: false, saved: [PDF], fileUrl: url });

      expect(element.querySelector('input[type="file"]')).toBeNull();
      expect(() => buttonByName(element, 'Remove, enquiry.pdf')).toThrow();
      expect(() => buttonByName(element, 'Download, enquiry.pdf')).not.toThrow();
      expect(textOf(element)).toContain(NOTE);
    });
  });

  it('has no accessibility violations', async () => {
    const { element } = render([PDF, SHEET], { saved: [PDF], fileUrl: url });

    await expectNoAxeViolations(element);
  });

  it('has none with nothing in it, or when it is only looked at', async () => {
    const empty = render();
    await expectNoAxeViolations(empty.element);

    const reading = render([PDF], { editable: false, saved: [PDF], fileUrl: url });
    await expectNoAxeViolations(reading.element);
  });
});
