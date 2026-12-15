import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FileDownloads } from '@erp/core';
import { ModalService, NotificationService } from '@erp/ui';
import { of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseFile } from '../../../../testing/images';
import { additionalDocument } from '../../../../testing/rfq';
import { RfqAdditionalDocuments } from './rfq-additional-documents';
import type { AdditionalDocumentKind, RfqBidAdditionalDocument, RfqBidDocument } from './rfq-bid-models';

const DATASHEET = additionalDocument(61);
const CERTIFICATE = additionalDocument(62, { documentTypeId: 4, documentType: 'Principal Quotation', fileName: 'certificate.pdf', size: 9000 });
/** A document of the other tab: it must be left alone, wherever it is in the list. */
const AUDIT = additionalDocument(63, { kind: 'icv_additional', fileName: 'audit.pdf' });

describe('RfqAdditionalDocuments', () => {
  const upload = vi.fn<(kind: AdditionalDocumentKind, file: File) => Observable<RfqBidDocument>>();
  const view = vi.fn();

  beforeEach(() => {
    upload.mockReset().mockImplementation((kind, file) => of({ id: 50, kind, fileName: file.name, contentType: 'application/pdf', size: file.size }));
    view.mockReset().mockResolvedValue('opened');
    TestBed.configureTestingModule({ providers: [{ provide: FileDownloads, useValue: { view } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  function render(
    documents: readonly RfqBidAdditionalDocument[] = [],
    options: {
      kind?: AdditionalDocumentKind;
      editable?: boolean;
      saved?: readonly RfqBidAdditionalDocument[];
      fileUrl?: ((documentId: number) => string) | null;
    } = {},
  ) {
    const fixture = TestBed.createComponent(RfqAdditionalDocuments);
    fixture.componentRef.setInput('kind', options.kind ?? 'technical_additional');
    fixture.componentRef.setInput('documents', documents);
    fixture.componentRef.setInput('saved', options.saved ?? []);
    fixture.componentRef.setInput('fileUrl', options.fileUrl ?? null);
    fixture.componentRef.setInput('documentTypes', [
      { id: 4, name: 'Principal Quotation' },
      { id: 5, name: 'Price Breakdown' },
    ]);
    fixture.componentRef.setInput('upload', upload);
    fixture.componentRef.setInput('editable', options.editable ?? true);
    const changed = vi.fn();
    fixture.componentInstance.documentsChange.subscribe(changed);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement, changed };
  }

  const url = (documentId: number) => `/api/v1/operations/rfqs/7/bid-documents/${documentId}/file`;
  const rows = (element: HTMLElement) => [...element.querySelectorAll<HTMLElement>('tbody tr')].map((row) => [...row.children].slice(0, 3).map((cell) => textOf(cell)));
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const dialogIsOpen = () => vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
  const pdf = (name = 'new.pdf') => new File(['%PDF-1.7'], name, { type: 'application/pdf' });

  describe('the table', () => {
    it('says there are none yet, and what for, on each of the two tabs', () => {
      const technical = render();
      expect(textOf(technical.element)).toContain('Additional documents');
      expect(textOf(technical.element)).toContain('No additional documents yet');
      expect(textOf(technical.element)).toContain('Any other document that goes with the technical details.');

      const icv = render([], { kind: 'icv_additional' });
      expect(textOf(icv.element)).toContain('Any other document that goes with the bidder ICV.');

      // A tab with none of its own is empty even when the other tab has some.
      expect(textOf(render([AUDIT]).element)).toContain('No additional documents yet');
    });

    it('is a table of its own, named for the tab it is on', () => {
      const technical = render([DATASHEET]);
      expect(technical.element.querySelector('table')?.getAttribute('aria-label')).toBe('Additional documents of the technical details');

      const icv = render([AUDIT], { kind: 'icv_additional' });
      expect(icv.element.querySelector('table')?.getAttribute('aria-label')).toBe('Additional documents of the bidder ICV');
    });

    it('numbers the documents of its tab from one, says what each is by its type, and shows the name and weight of the file', () => {
      const { element } = render([DATASHEET, CERTIFICATE]);

      expect(rows(element)).toEqual([
        ['1', 'Price Breakdown', 'datasheet.pdf, 51 KB'],
        ['2', 'Principal Quotation', 'certificate.pdf, 8.8 KB'],
      ]);
    });

    it('shows only the documents of its own tab, numbered among them, wherever they stand in the list of both', () => {
      const technical = render([AUDIT, DATASHEET, CERTIFICATE]);
      expect(rows(technical.element)).toEqual([
        ['1', 'Price Breakdown', 'datasheet.pdf, 51 KB'],
        ['2', 'Principal Quotation', 'certificate.pdf, 8.8 KB'],
      ]);

      const icv = render([AUDIT, DATASHEET, CERTIFICATE], { kind: 'icv_additional' });
      expect(rows(icv.element)).toEqual([['1', 'Price Breakdown', 'audit.pdf, 51 KB']]);
    });

    it('offers View, Edit and Delete for a document that was saved, named by its type and its place', () => {
      const { element } = render([DATASHEET, CERTIFICATE], { saved: [DATASHEET, CERTIFICATE], fileUrl: url });

      for (const name of ['View', 'Edit', 'Delete']) {
        expect(buttonByName(element, `${name}, Price Breakdown, no. 1`), name).toBeTruthy();
        expect(buttonByName(element, `${name}, Principal Quotation, no. 2`), name).toBeTruthy();
      }
    });
  });

  describe('adding a document', () => {
    it('asks for the type and the file, and for no date and no remarks', async () => {
      const { element } = render();

      buttonByName(element, 'Add document').click();
      await dialogIsOpen();

      expect(textOf(dialog())).toContain('Add additional document');
      expect(textOf(dialog())).toContain('Document type');
      expect(textOf(dialog())).toContain('Attachment');
      expect(textOf(dialog())).not.toContain('Expiry date');
      expect(textOf(dialog())).not.toContain('Remarks');
      const accepted = dialog().querySelector<HTMLInputElement>('input[type="file"]')?.accept.split(',') ?? [];
      expect(accepted).toEqual(expect.arrayContaining(['.pdf', '.png', '.docx', '.xlsx', '.pptx', '.zip']));
    });

    it('sends the file as one of its tab, and adds the document at the end of the whole list, leaving the other tab\'s alone', async () => {
      const { element, changed } = render([AUDIT, DATASHEET]);

      buttonByName(element, 'Add document').click();
      await dialogIsOpen();
      await chooseOption(dialog(), 'Document type', 'Principal Quotation');
      chooseFile(dialog(), pdf('test-report.pdf'));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(upload).toHaveBeenCalledExactlyOnceWith('technical_additional', expect.objectContaining({ name: 'test-report.pdf' }));
      expect(changed.mock.calls[0][0]).toEqual([
        AUDIT,
        DATASHEET,
        { id: 50, kind: 'technical_additional', documentTypeId: 4, documentType: 'Principal Quotation', fileName: 'test-report.pdf', contentType: 'application/pdf', size: 8 },
      ]);
    });

    it('sends the bidder ICV\'s as the other kind', async () => {
      const { element, changed } = render([], { kind: 'icv_additional' });

      buttonByName(element, 'Add document').click();
      await dialogIsOpen();
      await chooseOption(dialog(), 'Document type', 'Price Breakdown');
      chooseFile(dialog(), pdf());
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(upload).toHaveBeenCalledWith('icv_additional', expect.anything());
      expect(changed.mock.calls[0][0]).toEqual([expect.objectContaining({ kind: 'icv_additional', documentType: 'Price Breakdown' })]);
    });

    it('wants a type and a file, and sends nothing without them', async () => {
      const { element, changed } = render();

      buttonByName(element, 'Add document').click();
      await dialogIsOpen();
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Attachment is required.'));
      expect(upload).not.toHaveBeenCalled();
      expect(changed).not.toHaveBeenCalled();
    });

    it('keeps the window open and says why when the server refuses the file', async () => {
      upload.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 400, error: { code: 'rfq_bid_file.too_large', errors: { file: ['The file can be at most 10 MB.'] } } })));
      const { element, changed } = render();

      buttonByName(element, 'Add document').click();
      await dialogIsOpen();
      await chooseOption(dialog(), 'Document type', 'Price Breakdown');
      chooseFile(dialog(), pdf());
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('The file can be at most 10 MB.'));
      expect(changed).not.toHaveBeenCalled();
    });
  });

  describe('changing a document', () => {
    it('changes its type and keeps its file when no other is chosen: nothing is sent, and the file is still told of by its name', async () => {
      const { element, changed } = render([AUDIT, DATASHEET, CERTIFICATE], { saved: [AUDIT, DATASHEET, CERTIFICATE], fileUrl: url });

      buttonByName(element, 'Edit, Price Breakdown, no. 1').click();
      await dialogIsOpen();
      expect(textOf(dialog())).toContain('Edit additional document');
      expect(textOf(dialog())).toContain('datasheet.pdf');
      expect(textOf(dialog())).toContain('Leave this empty to keep it');
      await chooseOption(dialog(), 'Document type', 'Principal Quotation');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(upload).not.toHaveBeenCalled();
      expect(changed.mock.calls[0][0]).toEqual([AUDIT, { ...DATASHEET, documentTypeId: 4, documentType: 'Principal Quotation' }, CERTIFICATE]);
    });

    it('replaces the file when another is chosen: the document is the new file, in the same place', async () => {
      const { element, changed } = render([DATASHEET, AUDIT, CERTIFICATE], { saved: [DATASHEET, AUDIT, CERTIFICATE], fileUrl: url });

      buttonByName(element, 'Edit, Principal Quotation, no. 2').click();
      await dialogIsOpen();
      chooseFile(dialog(), pdf('certificate-v2.pdf'));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(changed.mock.calls[0][0]).toEqual([
        DATASHEET,
        AUDIT,
        { id: 50, kind: 'technical_additional', documentTypeId: 4, documentType: 'Principal Quotation', fileName: 'certificate-v2.pdf', contentType: 'application/pdf', size: 8 },
      ]);
    });
  });

  describe('deleting a document', () => {
    it('takes out the one that was chosen, by its place in the whole list, without asking: the RFQ keeps nothing until it is saved', () => {
      const same = additionalDocument(64);
      const { element, changed } = render([AUDIT, DATASHEET, same, CERTIFICATE], { saved: [AUDIT, DATASHEET, same, CERTIFICATE], fileUrl: url });

      buttonByName(element, 'Delete, Price Breakdown, no. 2').click();

      expect(changed).toHaveBeenCalledExactlyOnceWith([AUDIT, DATASHEET, CERTIFICATE]);
      expect(document.querySelector('[role="alertdialog"]')).toBeNull();
    });
  });

  describe('looking at a document', () => {
    it('asks for it from the address of the bid\'s documents, and offers the name it came with as the fallback', async () => {
      const { element } = render([DATASHEET], { saved: [DATASHEET], fileUrl: url });

      buttonByName(element, 'View, Price Breakdown, no. 1').click();

      await vi.waitFor(() => expect(view).toHaveBeenCalledExactlyOnceWith('/api/v1/operations/rfqs/7/bid-documents/61/file', 'datasheet.pdf'));
    });

    it('is not offered for a document that was only just sent, which belongs to nobody yet, nor for an RFQ that has not been saved', () => {
      const fresh = render([DATASHEET], { saved: [], fileUrl: url });
      expect(() => buttonByName(fresh.element, 'View, Price Breakdown, no. 1')).toThrow();

      const unsaved = render([DATASHEET], { saved: [DATASHEET], fileUrl: null });
      expect(() => buttonByName(unsaved.element, 'View, Price Breakdown, no. 1')).toThrow();
    });

    it('says so when the document cannot be opened', async () => {
      view.mockRejectedValue(new Error('offline'));
      const { element } = render([DATASHEET], { saved: [DATASHEET], fileUrl: url });

      buttonByName(element, 'View, Price Breakdown, no. 1').click();

      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['The document could not be opened. Try again.']));
    });
  });

  describe('when nothing can be changed', () => {
    it('offers only View, and has no way to add, change or delete a document', () => {
      const { element } = render([DATASHEET], { editable: false, saved: [DATASHEET], fileUrl: url });

      expect(buttonByName(element, 'View, Price Breakdown, no. 1')).toBeTruthy();
      for (const name of ['Add document', 'Edit, Price Breakdown, no. 1', 'Delete, Price Breakdown, no. 1']) {
        expect(() => buttonByName(element, name), name).toThrow();
      }
    });
  });

  describe('accessibility', () => {
    it('has no violations with documents in the table, with none, or while it is only being looked at', async () => {
      await expectNoAxeViolations(render([DATASHEET, CERTIFICATE], { saved: [DATASHEET, CERTIFICATE], fileUrl: url }).element);
      await expectNoAxeViolations(render().element);
      await expectNoAxeViolations(render([DATASHEET], { editable: false, saved: [DATASHEET], fileUrl: url }).element);
    });
  });
});
