import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FileDownloads } from '@erp/core';
import { ModalService } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseFile } from '../../../../testing/images';
import { RecordContacts } from './record-contacts';
import { DocumentDialog, type DocumentDialogData } from './document-dialog';
import { RecordDocuments } from './record-documents';
import type { ContactRow, DocumentRow, StoredFile } from './record-rows';

const STORED: StoredFile = { id: 31, fileName: 'licence.pdf', contentType: 'application/pdf', size: 15 };
const SAVED: DocumentRow = { id: 9, documentTypeId: 4, documentType: 'Trade licence', expiryDate: null, file: STORED, remarks: null };

const pdf = () => new File(['%PDF-1.4\n%%EOF'], 'licence.pdf', { type: 'application/pdf' });
const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
const dialogIsOpen = () => vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());

const download = vi.fn();

beforeEach(() => {
  download.mockReset().mockResolvedValue(undefined);
  TestBed.configureTestingModule({ providers: [{ provide: FileDownloads, useValue: { save: download } }] });
});

afterEach(() => TestBed.inject(ModalService).closeAll());

describe('RecordContacts', () => {
  function render(contacts: readonly ContactRow[] = []) {
    const fixture = TestBed.createComponent(RecordContacts);
    fixture.componentRef.setInput('contacts', contacts);
    fixture.componentRef.setInput('emptyDescription', 'The people you talk to at this supplier.');
    fixture.componentRef.setInput('editable', true);
    const changed = vi.fn();
    fixture.componentInstance.contactsChange.subscribe(changed);
    fixture.detectChanges();
    return { element: fixture.nativeElement as HTMLElement, changed };
  }

  it('says who the contacts are while there are none', () => {
    const { element } = render();

    expect(textOf(element)).toContain('The people you talk to at this supplier.');
  });

  it('adds a contact through its dialog', async () => {
    const { element, changed } = render();

    buttonByName(element, 'Add contact').click();
    await dialogIsOpen();
    typeInto(fieldByLabel(dialog(), 'Name'), '  Aisha  ');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(changed).toHaveBeenCalledWith([{ id: null, name: 'Aisha', number: null, designation: null, email: null }]));
  });
});

describe('RecordDocuments', () => {
  const upload = vi.fn();

  beforeEach(() => upload.mockReset().mockReturnValue(of(STORED)));

  function render(documents: readonly DocumentRow[] = [], fileUrl: ((documentId: number) => string) | null = null) {
    const fixture = TestBed.createComponent(RecordDocuments);
    fixture.componentRef.setInput('documents', documents);
    fixture.componentRef.setInput('saved', documents);
    fixture.componentRef.setInput('fileUrl', fileUrl);
    fixture.componentRef.setInput('types', [{ id: 4, name: 'Trade licence' }]);
    fixture.componentRef.setInput('upload', upload);
    fixture.componentRef.setInput('editable', true);
    const changed = vi.fn();
    fixture.componentInstance.documentsChange.subscribe(changed);
    fixture.detectChanges();
    return { element: fixture.nativeElement as HTMLElement, changed };
  }

  async function addTradeLicence(element: HTMLElement) {
    buttonByName(element, 'Add document').click();
    await dialogIsOpen();
    await chooseOption(dialog(), 'Document type', 'Trade licence');
    chooseFile(dialog(), pdf());
    buttonByName(dialog(), 'Save').click();
  }

  it('sends the chosen file with the upload it was given, and adds the row', async () => {
    const { element, changed } = render();

    await addTradeLicence(element);

    await vi.waitFor(() => expect(changed).toHaveBeenCalledWith([{ ...SAVED, id: null }]));
    expect(upload).toHaveBeenCalledWith(expect.objectContaining({ name: 'licence.pdf' }));
  });

  it('keeps the dialog open and says why when the server refuses the file', async () => {
    upload.mockReturnValue(
      throwError(() => new HttpErrorResponse({ status: 400, error: { code: 'supplier_file.unsupported_type', errors: { file: ['Attach a PDF.'] } } })),
    );
    const { element, changed } = render();

    await addTradeLicence(element);

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Attach a PDF.'));
    expect(changed).not.toHaveBeenCalled();
  });

  it('downloads a saved file from the address of its record', async () => {
    const { element } = render([SAVED], (documentId) => `/files/${documentId}`);

    buttonByName(element, 'Download, licence.pdf').click();

    await vi.waitFor(() => expect(download).toHaveBeenCalledWith('/files/9', 'licence.pdf'));
  });

  it('offers no download for a record that has not been saved', () => {
    const { element } = render([{ ...SAVED, id: null }]);

    expect(() => buttonByName(element, 'Download, licence.pdf')).toThrow();
  });

  it('has no accessibility violations', async () => {
    const { element } = render([SAVED], (documentId) => `/files/${documentId}`);

    await expectNoAxeViolations(element);
  });
});

describe('DocumentDialog', () => {
  const upload = vi.fn();

  beforeEach(() => upload.mockReset().mockReturnValue(of(STORED)));

  const TYPES = [{ id: 4, name: 'Trade licence' }];

  function open(data: Partial<DocumentDialogData> = {}) {
    return TestBed.inject(ModalService).open<DocumentDialog, DocumentRow, DocumentDialogData>(DocumentDialog, {
      title: 'Document',
      mode: data.document === undefined || data.document === null ? 'create' : 'edit',
      size: 'md',
      data: { document: null, types: TYPES, upload, ...data },
    });
  }

  const accepted = () => dialog().querySelector<HTMLInputElement>('input[type="file"]')?.accept.split(',') ?? [];

  describe('as the customers and the suppliers use it, which is the way it was', () => {
    it('asks for the type, the expiry date, the file and the remarks, and takes the kinds of file it always took', async () => {
      open();
      await dialogIsOpen();

      for (const label of ['Document type', 'Expiry date', 'Attachment', 'Remarks']) {
        expect(textOf(dialog()), label).toContain(label);
      }
      expect(textOf(dialog())).toContain('PDF, an image, or a Word, Excel or PowerPoint file.');
      expect(accepted()).toEqual(['.pdf', '.png', '.jpg', '.jpeg', '.webp', '.doc', '.docx', '.xls', '.xlsx', '.ppt', '.pptx']);
    });

    it('says what the file of the document it changes is called, while no other is chosen', async () => {
      open({ document: SAVED });
      await dialogIsOpen();

      expect(textOf(dialog())).toContain('licence.pdf');
    });
  });

  describe('as a record that keeps its documents differently asks it to be', () => {
    const OPTIONS: Partial<DocumentDialogData> = { expiry: false, remarks: false, hideFileName: true, accept: '.pdf,.zip', fileHint: 'A PDF or a .zip of them.' };

    it('leaves out the expiry date and the remarks, and takes the kinds of file it names, with the words it gives', async () => {
      open(OPTIONS);
      await dialogIsOpen();

      expect(textOf(dialog())).toContain('Document type');
      expect(textOf(dialog())).toContain('Attachment');
      expect(textOf(dialog())).not.toContain('Expiry date');
      expect(textOf(dialog())).not.toContain('Remarks');
      expect(textOf(dialog())).toContain('A PDF or a .zip of them.');
      expect(accepted()).toEqual(['.pdf', '.zip']);
    });

    it('does not say what the file of the document it changes is called, and does not need another to be chosen', async () => {
      const named: DocumentRow = { ...SAVED, file: { ...STORED, fileName: 'Quotation_ACME-Supplies-LLC.pdf' } };
      const ref = open({ ...OPTIONS, document: named });
      await dialogIsOpen();

      expect(dialog().innerHTML).not.toContain('ACME');
      buttonByName(dialog(), 'Save').click();

      // The row it gives back is the one it was given, with the same file, and nothing was sent.
      expect(await lastValueFrom(ref.closed)).toEqual(named);
      expect(upload).not.toHaveBeenCalled();
    });

    it('still wants a file for a document that is new', async () => {
      open(OPTIONS);
      await dialogIsOpen();
      await chooseOption(dialog(), 'Document type', 'Trade licence');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Attachment is required.'));
      expect(upload).not.toHaveBeenCalled();
    });
  });
});
