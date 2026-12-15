import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FileDownloads } from '@erp/core';
import { ModalService, NotificationService } from '@erp/ui';
import { of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { chooseFile } from '../../../../testing/images';
import { bidDocument } from '../../../../testing/rfq';
import { RfqBidDocuments } from './rfq-bid-documents';
import { ICV_ENTRIES, TECHNICAL_ENTRIES, type BidEntry, type RfqBidDocument, type RfqBidDocumentKind } from './rfq-bid-models';

const BID = bidDocument(31);
const CATALOGUE = bidDocument(32, { kind: 'catalogue', fileName: 'datasheet.pdf', size: 52_000 });

describe('RfqBidDocuments', () => {
  const upload = vi.fn<(kind: RfqBidDocumentKind, file: File) => Observable<RfqBidDocument>>();
  const view = vi.fn();

  beforeEach(() => {
    upload.mockReset().mockImplementation((kind, file) => of(bidDocument(40, { kind, fileName: file.name, size: file.size })));
    view.mockReset().mockResolvedValue('opened');
    TestBed.configureTestingModule({ providers: [{ provide: FileDownloads, useValue: { view } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  function render(
    documents: readonly RfqBidDocument[] = [],
    options: { editable?: boolean; saved?: readonly RfqBidDocument[]; fileUrl?: ((documentId: number) => string) | null; entries?: readonly BidEntry[] } = {},
  ) {
    const fixture = TestBed.createComponent(RfqBidDocuments);
    fixture.componentRef.setInput('entries', options.entries ?? TECHNICAL_ENTRIES);
    fixture.componentRef.setInput('documents', documents);
    fixture.componentRef.setInput('saved', options.saved ?? []);
    fixture.componentRef.setInput('fileUrl', options.fileUrl ?? null);
    fixture.componentRef.setInput('upload', upload);
    fixture.componentRef.setInput('editable', options.editable ?? true);
    const changed = vi.fn();
    fixture.componentInstance.documentsChange.subscribe(changed);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement, changed };
  }

  const url = (documentId: number) => `/api/v1/operations/rfqs/7/bid-documents/${documentId}/file`;
  /** What each row says: its number, the document and what is attached (the buttons of the last cell are looked for by name). */
  const rows = (element: HTMLElement) => [...element.querySelectorAll<HTMLElement>('tbody tr')].map((row) => [...row.children].slice(0, 3).map((cell) => textOf(cell)));
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const dialogIsOpen = () => vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
  const pdf = (name = 'new.pdf') => new File(['%PDF-1.7'], name, { type: 'application/pdf' });

  describe('the table', () => {
    it('has a row for each entry of the sheet that takes a file, with its number, and says that nothing is attached', () => {
      const { element } = render();

      expect(rows(element)).toEqual([
        ['3.3', 'Technical bid details', 'None'],
        ['3.4', 'Catalogue, drawing or datasheet', 'None'],
        ['3.7', 'Taziz invested supporting document', 'None'],
        ['3.8', 'Technical qualification statement', 'None'],
        ['3.9', 'Commercial qualification statement', 'None'],
        ['3.10', 'Power of attorney', 'None'],
      ]);
    });

    it('says what is attached to each entry, by the name and the weight of the file, and looks only at the entries it has', () => {
      const { element } = render([BID, CATALOGUE, bidDocument(33, { kind: 'icv_certificate', fileName: 'icv.pdf' })]);

      const [first, second, third] = rows(element);
      expect(first).toEqual(['3.3', 'Technical bid details', 'tech-bid.pdf, 3.0 KB']);
      expect(second).toEqual(['3.4', 'Catalogue, drawing or datasheet', 'datasheet.pdf, 51 KB']);
      expect(third[2]).toBe('None');
      expect(textOf(element)).not.toContain('icv.pdf');
    });

    it('can be the bidder ICV\'s two entries too', () => {
      const { element } = render([bidDocument(33, { kind: 'emiratization_report', fileName: 'mohre.pdf', size: 100 })], { entries: ICV_ENTRIES });

      expect(rows(element)).toEqual([
        ['3.11.3', 'ICV certificate', 'None'],
        ['3.11.5', 'Emiratization report, from MOHRE', 'mohre.pdf, 100 B'],
      ]);
    });
  });

  describe('attaching and replacing', () => {
    it('offers Attach for an entry with nothing, and Replace, View and Remove for one with a document that was saved', () => {
      const { element } = render([BID], { saved: [BID], fileUrl: url });

      expect(buttonByName(element, 'Attach, 3.4 Catalogue, drawing or datasheet')).toBeTruthy();
      for (const name of ['View', 'Replace', 'Remove']) {
        expect(buttonByName(element, `${name}, 3.3 Technical bid details`), name).toBeTruthy();
      }
      expect(() => buttonByName(element, 'Attach, 3.3 Technical bid details')).toThrow();
      expect(() => buttonByName(element, 'Replace, 3.4 Catalogue, drawing or datasheet')).toThrow();
    });

    it('sends the chosen file for the entry it was chosen for, and gives the list back with the new document', async () => {
      const { element, changed } = render([CATALOGUE]);

      buttonByName(element, 'Attach, 3.3 Technical bid details').click();
      await dialogIsOpen();
      expect(textOf(dialog())).toContain('3.3 Technical bid details');
      chooseFile(dialog(), pdf('offer.pdf'));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(upload).toHaveBeenCalledWith('technical_bid', expect.objectContaining({ name: 'offer.pdf' }));
      expect(changed.mock.calls[0][0]).toEqual([CATALOGUE, expect.objectContaining({ id: 40, kind: 'technical_bid', fileName: 'offer.pdf' })]);
    });

    it('replaces the document of its entry, and leaves the others as they are', async () => {
      const { element, changed } = render([BID, CATALOGUE], { saved: [BID, CATALOGUE], fileUrl: url });

      buttonByName(element, 'Replace, 3.3 Technical bid details').click();
      await dialogIsOpen();
      expect(textOf(dialog())).toContain('Replaces tech-bid.pdf');
      chooseFile(dialog(), pdf('offer-v2.pdf'));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(changed.mock.calls[0][0]).toEqual([CATALOGUE, expect.objectContaining({ id: 40, kind: 'technical_bid', fileName: 'offer-v2.pdf' })]);
    });

    it('wants a file, and sends nothing without one', async () => {
      const { element, changed } = render();

      buttonByName(element, 'Attach, 3.3 Technical bid details').click();
      await dialogIsOpen();
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Attachment is required.'));
      expect(upload).not.toHaveBeenCalled();
      expect(changed).not.toHaveBeenCalled();
    });

    it('keeps the window open and says why when the server refuses the file, in its own words', async () => {
      upload.mockReturnValue(
        throwError(() => new HttpErrorResponse({ status: 400, error: { code: 'rfq_bid_file.unsupported_type', errors: { file: ['Attach a PDF, a picture, an Office file or a .zip of them.'] } } })),
      );
      const { element, changed } = render();

      buttonByName(element, 'Attach, 3.3 Technical bid details').click();
      await dialogIsOpen();
      chooseFile(dialog(), pdf('offer.pdf'));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Attach a PDF, a picture, an Office file or a .zip of them.'));
      expect(changed).not.toHaveBeenCalled();
    });

    it('takes a .zip, which the file box allows', async () => {
      const { element } = render();

      buttonByName(element, 'Attach, 3.3 Technical bid details').click();
      await dialogIsOpen();

      const accepted = dialog().querySelector<HTMLInputElement>('input[type="file"]')?.accept ?? '';
      expect(accepted.split(',')).toEqual(expect.arrayContaining(['.pdf', '.png', '.docx', '.xlsx', '.pptx', '.zip']));
    });
  });

  describe('removing', () => {
    it('takes only the document of its entry out of the list, without asking: the RFQ keeps nothing until it is saved', () => {
      const { element, changed } = render([BID, CATALOGUE], { saved: [BID, CATALOGUE], fileUrl: url });

      buttonByName(element, 'Remove, 3.3 Technical bid details').click();

      expect(changed).toHaveBeenCalledExactlyOnceWith([CATALOGUE]);
      expect(document.querySelector('[role="alertdialog"]')).toBeNull();
    });
  });

  describe('looking at a document', () => {
    it('asks for it from the address of its RFQ, under its own name', async () => {
      const { element } = render([BID], { saved: [BID], fileUrl: url });

      buttonByName(element, 'View, 3.3 Technical bid details').click();

      await vi.waitFor(() => expect(view).toHaveBeenCalledExactlyOnceWith('/api/v1/operations/rfqs/7/bid-documents/31/file', 'tech-bid.pdf'));
    });

    it('is not offered for a document that was only just sent, which belongs to nobody yet, nor for an RFQ that has not been saved', () => {
      const fresh = render([BID], { saved: [], fileUrl: url });
      expect(() => buttonByName(fresh.element, 'View, 3.3 Technical bid details')).toThrow();

      const unsaved = render([BID], { saved: [BID], fileUrl: null });
      expect(() => buttonByName(unsaved.element, 'View, 3.3 Technical bid details')).toThrow();
    });

    it('says so when the document cannot be opened', async () => {
      view.mockRejectedValue(new Error('offline'));
      const { element } = render([BID], { saved: [BID], fileUrl: url });

      buttonByName(element, 'View, 3.3 Technical bid details').click();

      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['The document could not be opened. Try again.']));
    });
  });

  describe('when nothing can be changed', () => {
    it('offers only View, for what was saved: nothing to attach, replace or remove', () => {
      const { element } = render([BID], { editable: false, saved: [BID], fileUrl: url });

      expect(buttonByName(element, 'View, 3.3 Technical bid details')).toBeTruthy();
      for (const name of ['Attach, 3.4 Catalogue, drawing or datasheet', 'Replace, 3.3 Technical bid details', 'Remove, 3.3 Technical bid details']) {
        expect(() => buttonByName(element, name), name).toThrow();
      }
    });
  });

  it('has no accessibility violations', async () => {
    const { element } = render([BID], { saved: [BID], fileUrl: url });

    await expectNoAxeViolations(element);
  });

  it('has none while it is only being looked at', async () => {
    const { element } = render([BID], { editable: false, saved: [BID], fileUrl: url });

    await expectNoAxeViolations(element);
  });

  it('has none in the window that attaches a file', async () => {
    const { element } = render();
    buttonByName(element, 'Attach, 3.3 Technical bid details').click();
    await dialogIsOpen();

    await expectNoAxeViolations(dialog());
  });
});
