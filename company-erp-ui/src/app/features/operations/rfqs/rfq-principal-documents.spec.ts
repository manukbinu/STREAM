import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FormControl, FormGroup } from '@angular/forms';
import { FileDownloads } from '@erp/core';
import { ModalService, NotificationService, provideValidationMessages } from '@erp/ui';
import { of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseFile } from '../../../../testing/images';
import { principalDocument } from '../../../../testing/rfq';
import type { StoredFile } from '../record-parts/record-rows';
import { BID_VALIDATION_MESSAGES, validPercent, type IcvType, type PrincipalStructure, type RfqPrincipalDocument } from './rfq-bid-models';
import { RfqPrincipalDocuments, type PrincipalStatus } from './rfq-principal-documents';

const QUOTATION = principalDocument(41);
const BREAKDOWN = principalDocument(42, { documentTypeId: 5, documentType: 'Price Breakdown', contentType: 'application/vnd.ms-excel', size: 9000 });
/** A document as a server that said too much would send it: the file's own name, which names the supplier. It must never be shown. */
const NAMED = { ...principalDocument(43), fileName: 'Quotation_ACME-Supplies-LLC.pdf' } as RfqPrincipalDocument;

/** The window's `principal` group, built as the window builds it. */
const principalGroup = () =>
  new FormGroup({
    icvType: new FormControl<IcvType | null>(null),
    structure: new FormControl<PrincipalStructure | null>(null),
    icvScore: new FormControl('', { nonNullable: true, validators: [validPercent] }),
    documents: new FormControl<readonly RfqPrincipalDocument[]>([], { nonNullable: true }),
  });

describe('RfqPrincipalDocuments', () => {
  const upload = vi.fn<(file: File) => Observable<StoredFile>>();
  const view = vi.fn();

  beforeEach(() => {
    // What the window sends: a file with no name worth showing.
    upload.mockReset().mockImplementation((file) => of({ id: 50, fileName: '', contentType: 'application/pdf', size: file.size }));
    view.mockReset().mockResolvedValue('opened');
    TestBed.configureTestingModule({ providers: [{ provide: FileDownloads, useValue: { view } }, provideValidationMessages(BID_VALIDATION_MESSAGES)] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  function render(
    documents: readonly RfqPrincipalDocument[] = [],
    options: {
      editable?: boolean;
      status?: PrincipalStatus;
      failure?: string | null;
      saved?: readonly RfqPrincipalDocument[];
      fileUrl?: ((documentId: number) => string) | null;
      group?: ReturnType<typeof principalGroup>;
    } = {},
  ) {
    const group = options.group ?? principalGroup();
    const fixture = TestBed.createComponent(RfqPrincipalDocuments);
    fixture.componentRef.setInput('group', group);
    fixture.componentRef.setInput('documents', documents);
    fixture.componentRef.setInput('saved', options.saved ?? []);
    fixture.componentRef.setInput('fileUrl', options.fileUrl ?? null);
    fixture.componentRef.setInput('documentTypes', [
      { id: 4, name: 'Principal Quotation' },
      { id: 5, name: 'Price Breakdown' },
    ]);
    fixture.componentRef.setInput('upload', upload);
    fixture.componentRef.setInput('editable', options.editable ?? true);
    fixture.componentRef.setInput('status', options.status ?? 'ready');
    fixture.componentRef.setInput('failure', options.failure ?? null);
    const changed = vi.fn();
    const retried = vi.fn();
    fixture.componentInstance.documentsChange.subscribe(changed);
    fixture.componentInstance.retry.subscribe(retried);
    fixture.detectChanges();
    return { fixture, group, element: fixture.nativeElement as HTMLElement, changed, retried };
  }

  const url = (documentId: number) => `/api/v1/operations/rfqs/7/principal/documents/${documentId}/file`;
  const rows = (element: HTMLElement) => [...element.querySelectorAll<HTMLElement>('tbody tr')].map((row) => [...row.children].slice(0, 3).map((cell) => textOf(cell)));
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const dialogIsOpen = () => vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
  const pdf = (name = 'quotation.pdf') => new File(['%PDF-1.7\n%%EOF'], name, { type: 'application/pdf' });

  describe('the ICV of the principal', () => {
    it('has the three answers of the sheet, by their numbers, and holds what is chosen and typed', async () => {
      const { element, group } = render();

      for (const label of ['3.12.4.1 Type', '3.12.4.2 Consortium or Joint Venture or Not Applicable', '3.12.4.3 ICV percentage in latest/valid certificate']) {
        expect(textOf(element), label).toContain(label);
      }

      await chooseOption(element, '3.12.4.1 Type', 'Service Provider');
      await chooseOption(element, '3.12.4.2', 'Joint Venture');
      typeInto(fieldByLabel(element, '3.12.4.3 ICV percentage'), '55.5');

      expect(group.getRawValue()).toMatchObject({ icvType: 'service_provider', structure: 'joint_venture', icvScore: '55.5' });
      expect(group.dirty).toBe(true);
    });

    it('says what is wrong with the percentage, once it has been looked at', async () => {
      const { element, group, fixture } = render();

      typeInto(fieldByLabel(element, '3.12.4.3 ICV percentage'), '101');
      group.controls.icvScore.markAsTouched();
      fixture.detectChanges();

      await vi.waitFor(() => expect(textOf(element)).toContain('Enter a percentage from 0 to 100, with at most two decimals.'));
    });
  });

  describe('the table', () => {
    it('says there are none yet, and what the documents are', () => {
      const { element } = render();

      expect(textOf(element)).toContain('No principal documents yet');
      expect(textOf(element)).toContain("The principal's quotation, price breakdown and agency agreement certificate.");
    });

    it('numbers the documents from one, and says what each is by its type, its kind and its size', () => {
      const { element } = render([QUOTATION, BREAKDOWN]);

      expect(rows(element)).toEqual([
        ['1', 'Principal Quotation', 'PDF, 240 KB'],
        ['2', 'Price Breakdown', 'Excel, 8.8 KB'],
      ]);
    });

    it('never says what a file was called, wherever it could: the table, the buttons, the titles, the dialog', async () => {
      const { element } = render([NAMED], { saved: [NAMED], fileUrl: url });

      expect(element.innerHTML).not.toContain('ACME');
      expect(element.innerHTML).not.toContain('Quotation_');

      buttonByName(element, 'Edit, Principal Quotation, no. 1').click();
      await dialogIsOpen();
      expect(dialog().innerHTML).not.toContain('ACME');
      expect(dialog().innerHTML).not.toContain('Quotation_');
    });

    it('offers View, Edit and Delete for a document that was saved, named by its type and its place', () => {
      const { element } = render([QUOTATION, BREAKDOWN], { saved: [QUOTATION, BREAKDOWN], fileUrl: url });

      for (const name of ['View', 'Edit', 'Delete']) {
        expect(buttonByName(element, `${name}, Principal Quotation, no. 1`), name).toBeTruthy();
        expect(buttonByName(element, `${name}, Price Breakdown, no. 2`), name).toBeTruthy();
      }
    });
  });

  describe('adding a document', () => {
    it('asks for the type and the file, and for no date and no remarks: a principal\'s quotation has neither', async () => {
      const { element } = render();

      buttonByName(element, 'Add document').click();
      await dialogIsOpen();

      expect(textOf(dialog())).toContain('Document type');
      expect(textOf(dialog())).toContain('Attachment');
      expect(textOf(dialog())).not.toContain('Expiry date');
      expect(textOf(dialog())).not.toContain('Remarks');
      const accepted = dialog().querySelector<HTMLInputElement>('input[type="file"]')?.accept.split(',') ?? [];
      expect(accepted).toEqual(expect.arrayContaining(['.pdf', '.png', '.docx', '.xlsx', '.pptx', '.zip']));
    });

    it('sends the file, and adds the document at the end, as the file it is: its id is the file\'s', async () => {
      const { element, changed } = render([QUOTATION]);

      buttonByName(element, 'Add document').click();
      await dialogIsOpen();
      await chooseOption(dialog(), 'Document type', 'Price Breakdown');
      chooseFile(dialog(), pdf('breakdown.pdf'));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(upload).toHaveBeenCalledWith(expect.objectContaining({ name: 'breakdown.pdf' }));
      expect(changed.mock.calls[0][0]).toEqual([QUOTATION, { id: 50, documentTypeId: 5, documentType: 'Price Breakdown', contentType: 'application/pdf', size: 14 }]);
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
      await chooseOption(dialog(), 'Document type', 'Principal Quotation');
      chooseFile(dialog(), pdf());
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('The file can be at most 10 MB.'));
      expect(changed).not.toHaveBeenCalled();
    });
  });

  describe('changing a document', () => {
    it('changes its type and keeps its file when no other is chosen: nothing is sent', async () => {
      const { element, changed } = render([QUOTATION, BREAKDOWN], { saved: [QUOTATION, BREAKDOWN], fileUrl: url });

      buttonByName(element, 'Edit, Principal Quotation, no. 1').click();
      await dialogIsOpen();
      expect(textOf(dialog())).toContain('Leave this empty to keep it');
      await chooseOption(dialog(), 'Document type', 'Price Breakdown');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(upload).not.toHaveBeenCalled();
      expect(changed.mock.calls[0][0]).toEqual([{ ...QUOTATION, documentTypeId: 5, documentType: 'Price Breakdown' }, BREAKDOWN]);
    });

    it('replaces the file when another is chosen: the document is the new file', async () => {
      const { element, changed } = render([QUOTATION, BREAKDOWN], { saved: [QUOTATION, BREAKDOWN], fileUrl: url });

      buttonByName(element, 'Edit, Price Breakdown, no. 2').click();
      await dialogIsOpen();
      chooseFile(dialog(), pdf('breakdown-v2.pdf'));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(changed.mock.calls[0][0]).toEqual([QUOTATION, { id: 50, documentTypeId: 5, documentType: 'Price Breakdown', contentType: 'application/pdf', size: 14 }]);
    });
  });

  describe('deleting a document', () => {
    it('takes out the one that was chosen, by its place, without asking: the RFQ keeps nothing until it is saved', () => {
      const same = principalDocument(44);
      const { element, changed } = render([QUOTATION, same, BREAKDOWN], { saved: [QUOTATION, same, BREAKDOWN], fileUrl: url });

      buttonByName(element, 'Delete, Principal Quotation, no. 2').click();

      expect(changed).toHaveBeenCalledExactlyOnceWith([QUOTATION, BREAKDOWN]);
      expect(document.querySelector('[role="alertdialog"]')).toBeNull();
    });
  });

  describe('looking at a document', () => {
    it('asks for it from the address of its own, and offers the server\'s name as the fallback only', async () => {
      const { element } = render([QUOTATION], { saved: [QUOTATION], fileUrl: url });

      buttonByName(element, 'View, Principal Quotation, no. 1').click();

      await vi.waitFor(() => expect(view).toHaveBeenCalledExactlyOnceWith('/api/v1/operations/rfqs/7/principal/documents/41/file', 'Principal document'));
    });

    it('is not offered for a document that was only just sent, which belongs to nobody yet, nor for an RFQ that has not been saved', () => {
      const fresh = render([QUOTATION], { saved: [], fileUrl: url });
      expect(() => buttonByName(fresh.element, 'View, Principal Quotation, no. 1')).toThrow();

      const unsaved = render([QUOTATION], { saved: [QUOTATION], fileUrl: null });
      expect(() => buttonByName(unsaved.element, 'View, Principal Quotation, no. 1')).toThrow();
    });

    it('says so when the document cannot be opened', async () => {
      view.mockRejectedValue(new Error('offline'));
      const { element } = render([QUOTATION], { saved: [QUOTATION], fileUrl: url });

      buttonByName(element, 'View, Principal Quotation, no. 1').click();

      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['The document could not be opened. Try again.']));
    });
  });

  describe('when nothing can be changed', () => {
    it('offers only View, shows the ICV as plain values, and has no way to add, change or delete a document', () => {
      const group = principalGroup();
      group.patchValue({ icvType: 'goods_manufacturer', structure: 'consortium', icvScore: '55' });
      const { element } = render([QUOTATION], { editable: false, saved: [QUOTATION], fileUrl: url, group });

      expect(buttonByName(element, 'View, Principal Quotation, no. 1')).toBeTruthy();
      for (const name of ['Add document', 'Edit, Principal Quotation, no. 1', 'Delete, Principal Quotation, no. 1']) {
        expect(() => buttonByName(element, name), name).toThrow();
      }
      expect(element.querySelectorAll('input, textarea').length).toBe(0);
      for (const shown of ['Goods Manufacturer', 'Consortium', '55']) {
        expect(textOf(element), shown).toContain(shown);
      }
    });
  });

  describe('while the principal\'s part is being read, or could not be', () => {
    it('shows that it is loading, and no table and no fields', () => {
      const { element } = render([], { status: 'loading' });

      expect(textOf(element)).toContain('Loading the principal documents');
      expect(element.querySelector('table')).toBeNull();
      expect(element.querySelector('input')).toBeNull();
    });

    it('says why it could not be read, in the server\'s words, and asks again when told to', () => {
      const { element, retried } = render([], { status: 'failed', failure: 'The service is not answering.' });

      expect(textOf(element)).toContain('The principal documents could not be loaded');
      expect(textOf(element)).toContain('The service is not answering.');
      buttonByName(element, 'Try again').click();

      expect(retried).toHaveBeenCalledOnce();
    });
  });

  describe('accessibility', () => {
    it('has no violations with documents in the table', async () => {
      const { element } = render([QUOTATION, BREAKDOWN], { saved: [QUOTATION, BREAKDOWN], fileUrl: url });

      await expectNoAxeViolations(element);
    });

    it('has none with an empty table', async () => {
      const { element } = render();

      await expectNoAxeViolations(element);
    });

    it('has none while it is only being looked at', async () => {
      const { element } = render([QUOTATION], { editable: false, saved: [QUOTATION], fileUrl: url });

      await expectNoAxeViolations(element);
    });

    it('has none while it is loading, or when it could not be read', async () => {
      await expectNoAxeViolations(render([], { status: 'loading' }).element);
      await expectNoAxeViolations(render([], { status: 'failed', failure: 'The service is not answering.' }).element);
    });

    it('has none in the window that adds a document', async () => {
      const { element } = render();
      buttonByName(element, 'Add document').click();
      await dialogIsOpen();

      await expectNoAxeViolations(dialog());
    });
  });
});
