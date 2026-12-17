import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ModalService, NotificationService } from '@erp/ui';
import { Observable, Subject, lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseFile } from '../../../../testing/images';
import { LEAVE_OUT_PAUSE_MS, SupplierImportDialog } from './supplier-import-dialog';
import type { SupplierImportRemark, SupplierImportResult } from './supplier-models';
import { SuppliersApi } from './suppliers-api';

const reading = (overrides: Partial<SupplierImportResult> = {}): SupplierImportResult => ({
  committed: false,
  rowsRead: 21521,
  rowsLeftOut: 146,
  rowsRefused: 0,
  suppliers: { added: 1462, existing: 0 },
  manufacturers: { added: 5679, existing: 0 },
  items: { added: 30, existing: 1142 },
  itemSuppliers: { added: 16717, existing: 0 },
  supplierManufacturers: { added: 6160, existing: 0 },
  approvals: { added: 21375, existing: 0 },
  itemManufacturers: { added: 9432, existing: 0 },
  supplierGroups: { added: 2051, existing: 0 },
  remarks: [],
  remarksTotal: 0,
  ...overrides,
});

/** A list that is all there already: nothing in it would add anything. */
const NOTHING_NEW = reading({
  suppliers: { added: 0, existing: 1462 },
  manufacturers: { added: 0, existing: 5679 },
  items: { added: 0, existing: 1172 },
  itemSuppliers: { added: 0, existing: 16717 },
  supplierManufacturers: { added: 0, existing: 6160 },
  approvals: { added: 0, existing: 21375 },
  itemManufacturers: { added: 0, existing: 9432 },
  supplierGroups: { added: 0, existing: 2051 },
});

const remark = (row: number, severity: SupplierImportRemark['severity'], message: string, number: string | null = null): SupplierImportRemark => ({
  row,
  number,
  code: `supplier_import.${severity}`,
  severity,
  message,
});

const workbook = (name = 'Approved vendor list.xlsx') => new File(['xlsx'], name, { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });
const refusal = (status: number, code: string, detail: string) => throwError(() => new HttpErrorResponse({ status, error: { code, detail } }));

describe('SupplierImportDialog', () => {
  const checkImport = vi.fn<SuppliersApi['checkImport']>();
  const doImport = vi.fn<SuppliersApi['import']>();
  const leftOut = vi.fn<SuppliersApi['leftOut']>();

  beforeEach(() => {
    checkImport.mockReset().mockReturnValue(of(reading()));
    doImport.mockReset().mockReturnValue(of(reading({ committed: true })));
    leftOut.mockReset().mockReturnValue(of([]));
    TestBed.configureTestingModule({ providers: [{ provide: SuppliersApi, useValue: { checkImport, import: doImport, leftOut } }] });
  });

  afterEach(async () => {
    TestBed.inject(ModalService).closeAll();
    // What is opened next must not be mistaken for the window that is going.
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
  });

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const hasText = (text: string) => textOf(dialog()).includes(text);
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const footer = () => [...dialog().querySelectorAll('footer button')].map((button) => textOf(button));
  const leaveOutBox = () => fieldByLabel(dialog(), 'Vendors to leave out') as HTMLTextAreaElement;

  async function open() {
    const ref = TestBed.inject(ModalService).open<SupplierImportDialog, SupplierImportResult>(SupplierImportDialog, { title: 'Import approved vendor list', mode: 'create', size: 'lg' });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  /** Chooses a file and waits until the window has said what it found. */
  async function choose(file = workbook(), until = 'rows read') {
    chooseFile(dialog(), file);
    await vi.waitFor(() => expect(hasText(until)).toBe(true));
  }

  const importNow = () => buttonByName(dialog(), 'Import').click();
  /** The pause after the vendors to leave out have changed, which takes real time. */
  const afterThePause = { timeout: LEAVE_OUT_PAUSE_MS * 6 };

  describe('what it asks for', () => {
    it('asks for an Excel file and the vendors to leave out, says that nothing is saved until Import is pressed, and has Import as its primary button', async () => {
      await open();

      expect(hasText('Import approved vendor list')).toBe(true);
      expect(hasText('Excel file')).toBe(true);
      expect(hasText('Vendors to leave out')).toBe(true);
      expect(hasText('nothing is saved until you press Import')).toBe(true);
      expect(hasText('Your own company\'s vendor number belongs here')).toBe(true);
      expect(footer()).toEqual(['Cancel', 'Import']);
    });

    it('takes one Excel file of either format, and nothing else', async () => {
      await open();

      const picker = dialog().querySelector('input[type="file"]') as HTMLInputElement;
      expect(picker.accept).toBe('.xlsx,.xls');
      expect(picker.multiple).toBe(false);
    });

    it('wants a file, and sends nothing without one', async () => {
      await open();

      importNow();

      await vi.waitFor(() => expect(hasText('Excel file is required.')).toBe(true));
      expect(checkImport).not.toHaveBeenCalled();
      expect(doImport).not.toHaveBeenCalled();
    });
  });

  describe('the vendors to leave out', () => {
    it('offers the numbers the company left out last time, one on each line, without making the window count as changed', async () => {
      leftOut.mockReturnValue(of(['91010452', '91010999']));
      const ref = await open();

      await vi.waitFor(() => expect(leaveOutBox().value).toBe('91010452\n91010999'));
      expect(leftOut).toHaveBeenCalledOnce();

      // Nothing the person typed or chose: Cancel closes without asking whether to throw it away.
      buttonByName(dialog(), 'Cancel').click();
      await lastValueFrom(ref.closed, { defaultValue: undefined });
      expect(document.querySelector('[role="alertdialog"]')).toBeNull();
    });

    it('leaves the box empty when there are none, and when they could not be had', async () => {
      await open();
      expect(leaveOutBox().value).toBe('');
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      leftOut.mockReturnValue(refusal(500, 'server.error', 'Failed.'));
      await open();
      expect(leaveOutBox().value).toBe('');
      expect(hasText('Failed.')).toBe(false);
    });

    it('does not take the box from a person who has already typed in it', async () => {
      const answer = new Subject<readonly string[]>();
      leftOut.mockReturnValue(answer);
      await open();

      typeInto(leaveOutBox(), '91010452');
      answer.next(['91010999']);
      answer.complete();

      await new Promise((resolve) => setTimeout(resolve, 20));
      expect(leaveOutBox().value).toBe('91010452');
    });

    it('is sent with the file, as the person typed it, when the file is read and when it is imported', async () => {
      leftOut.mockReturnValue(of(['91010452']));
      await open();
      await vi.waitFor(() => expect(leaveOutBox().value).toBe('91010452'));
      const file = workbook();

      await choose(file);
      importNow();

      expect(checkImport).toHaveBeenCalledExactlyOnceWith(file, '91010452');
      await vi.waitFor(() => expect(doImport).toHaveBeenCalledExactlyOnceWith(file, '91010452'));
    });

    it('reads the file again, with what is typed, once the person stops changing it, and not before', async () => {
      await open();
      const file = workbook();
      await choose(file);
      expect(checkImport).toHaveBeenCalledTimes(1);

      typeInto(leaveOutBox(), '9101');
      typeInto(leaveOutBox(), '91010452, 91010999');
      // At once the window says it is reading again, so that what it says is never about other numbers than the ones on screen.
      await vi.waitFor(() => expect(hasText('Reading the file…')).toBe(true));
      expect(checkImport).toHaveBeenCalledTimes(1);

      await vi.waitFor(() => expect(checkImport).toHaveBeenCalledTimes(2), afterThePause);
      expect(checkImport).toHaveBeenLastCalledWith(file, '91010452, 91010999');
      await vi.waitFor(() => expect(hasText('Reading the file…')).toBe(false));
      expect(hasText('Ready to import')).toBe(true);
    });

    it('does not let Import go ahead on a reading that is about other numbers than the ones on screen', async () => {
      await open();
      await choose();

      typeInto(leaveOutBox(), '91010452');
      importNow();

      await vi.waitFor(() => expect(hasText('The file is still being read.')).toBe(true));
      expect(doImport).not.toHaveBeenCalled();
    });

    it('reads nothing when there is no file, whatever is typed', async () => {
      await open();

      typeInto(leaveOutBox(), '91010452');
      await new Promise((resolve) => setTimeout(resolve, LEAVE_OUT_PAUSE_MS + 200));

      expect(checkImport).not.toHaveBeenCalled();
      expect(hasText('Reading the file…')).toBe(false);
    });
  });

  describe('reading the file', () => {
    it('reads the file as soon as it is chosen, and says what importing it would do, without saving anything', async () => {
      await open();
      const file = workbook();

      await choose(file);

      expect(checkImport).toHaveBeenCalledExactlyOnceWith(file, '');
      expect(doImport).not.toHaveBeenCalled();
      expect(hasText('Ready to import')).toBe(true);
      expect(hasText('21,521 rows read: 146 left out, 0 cannot be loaded.')).toBe(true);
      expect(hasText('What is there already is never changed, switched on or off, or deleted.')).toBe(true);
    });

    it('says what it would add and what is there already, kind by kind, in a table, with a separator for thousands', async () => {
      await open();

      await choose();

      expect([...dialog().querySelectorAll('thead th')].map((heading) => textOf(heading))).toEqual(['In the file', 'Will be added', 'Already there']);
      const rows = [...dialog().querySelectorAll('tbody tr')].map((row) => [...row.querySelectorAll('th, td')].map((cell) => textOf(cell)));
      expect(rows).toEqual([
        ['Suppliers', '1,462', '0'],
        ['Manufacturers (suppliers of the Manufacturer category)', '5,679', '0'],
        ['Items', '30', '1,142'],
        ['Suppliers named for an item', '16,717', '0'],
        ['Manufacturers named for an item', '9,432', '0'],
        ['Manufacturers a supplier deals in', '6,160', '0'],
        ['Groups a supplier deals in', '2,051', '0'],
        ['What a supplier is approved for on an item', '21,375', '0'],
      ]);
    });

    it('says what it would add of the manufacturers an item may come from and of the groups a supplier deals in, and what is there already, as it says the rest', async () => {
      checkImport.mockReturnValue(of(reading({ itemManufacturers: { added: 150, existing: 1234 }, supplierGroups: { added: 7, existing: 1500 } })));
      await open();

      await choose();

      const rows = [...dialog().querySelectorAll('tbody tr')].map((row) => [...row.querySelectorAll('th, td')].map((cell) => textOf(cell)));
      expect(rows).toContainEqual(['Manufacturers named for an item', '150', '1,234']);
      expect(rows).toContainEqual(['Groups a supplier deals in', '7', '1,500']);
      expect(rows).toHaveLength(8);
    });

    it('says one row in the singular', async () => {
      checkImport.mockReturnValue(of(reading({ rowsRead: 1, rowsLeftOut: 0, rowsRefused: 0 })));
      await open();

      await choose(workbook(), '1 row read');

      expect(hasText('1 row read: 0 left out, 0 cannot be loaded.')).toBe(true);
    });

    it('says it is reading while it takes, and what it found when it is done', async () => {
      const answer = new Subject<SupplierImportResult>();
      checkImport.mockReturnValue(answer);
      await open();

      chooseFile(dialog(), workbook());
      await vi.waitFor(() => expect(hasText('Reading the file…')).toBe(true));
      expect(hasText('rows read')).toBe(false);

      answer.next(reading());
      answer.complete();

      await vi.waitFor(() => expect(hasText('21,521 rows read')).toBe(true));
      expect(hasText('Reading the file…')).toBe(false);
    });

    it('puts an earlier reading aside when another file is chosen: only the last file is what is imported', async () => {
      const first = new Subject<SupplierImportResult>();
      let cancelled = false;
      checkImport.mockImplementationOnce(
        () =>
          new Observable((subscriber) => {
            first.subscribe(subscriber);
            return () => (cancelled = true);
          }),
      );
      await open();
      chooseFile(dialog(), workbook('first.xlsx'));
      await vi.waitFor(() => expect(hasText('Reading the file…')).toBe(true));

      checkImport.mockReturnValue(of(reading({ rowsRead: 5, rowsLeftOut: 0 })));
      chooseFile(dialog(), workbook('second.xlsx'));
      await vi.waitFor(() => expect(hasText('5 rows read')).toBe(true));
      first.next(reading({ rowsRead: 99 }));

      expect(cancelled).toBe(true);
      expect(hasText('99 rows read')).toBe(false);
      expect(checkImport).toHaveBeenCalledTimes(2);
    });

    it('says plainly that nothing would be added when all of it is there already, and does not import it', async () => {
      checkImport.mockReturnValue(of(NOTHING_NEW));
      await open();
      await choose();

      expect(hasText('Nothing to add')).toBe(true);
      expect(hasText('Everything in the file that is not left out is there already, so there is nothing to add.')).toBe(true);
      importNow();

      await vi.waitFor(() => expect(hasText('There is nothing in this file to add.')).toBe(true));
      expect(doImport).not.toHaveBeenCalled();
    });

    it('goes ahead for a list that adds only a link, such as what a supplier is approved for', async () => {
      checkImport.mockReturnValue(of({ ...NOTHING_NEW, approvals: { added: 4, existing: 21371 } }));
      await open();
      await choose();

      expect(hasText('Ready to import')).toBe(true);
      importNow();

      await vi.waitFor(() => expect(doImport).toHaveBeenCalledOnce());
    });

    it.each([
      ['the manufacturers an item may come from', { itemManufacturers: { added: 4, existing: 9428 } }],
      ['the groups a supplier deals in', { supplierGroups: { added: 3, existing: 2048 } }],
    ])('goes ahead for a list that adds only %s, to what is there already', async (_what, only) => {
      checkImport.mockReturnValue(of({ ...NOTHING_NEW, ...only }));
      await open();
      await choose();

      expect(hasText('Ready to import')).toBe(true);
      expect(hasText('Nothing to add')).toBe(false);
      importNow();

      await vi.waitFor(() => expect(doImport).toHaveBeenCalledOnce());
    });

    it('is a warning when a row cannot be loaded, and good news only when nothing is wrong', async () => {
      checkImport.mockReturnValue(of(reading({ rowsRefused: 1, remarks: [remark(7, 'warning', 'No vendor number.')], remarksTotal: 1 })));
      await open();
      await choose();
      expect([...dialog().querySelectorAll('erp-alert .alert')].map((alert) => alert.getAttribute('data-tone'))).toEqual(['warning']);
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      checkImport.mockReturnValue(of(reading()));
      await open();
      await choose();
      expect([...dialog().querySelectorAll('erp-alert .alert')].map((alert) => alert.getAttribute('data-tone'))).toEqual(['success']);
    });
  });

  describe('what it says to look at', () => {
    const remarks = [
      remark(4, 'info', 'Item 160508 was added.', '160508'),
      remark(9, 'check', 'The manufacturer goes by a name one of yours has.', '29010420'),
      remark(7, 'warning', 'The vendor name is missing.', '91000020'),
      remark(3, 'info', 'A name was tidied.', '91000030'),
    ];

    it('lists the rows to look at, the rows that cannot be loaded first, each with its row and number', async () => {
      checkImport.mockReturnValue(of(reading({ rowsRefused: 1, remarks, remarksTotal: 4 })));
      await open();

      await choose();

      const toLook = [...dialog().querySelectorAll('ul[aria-label="Rows to look at"] li')].map((item) => textOf(item));
      expect(toLook).toEqual(['Warning Row 7, 91000020: The vendor name is missing.', 'Check Row 9, 29010420: The manufacturer goes by a name one of yours has.']);
      expect(hasText('To look at')).toBe(true);
    });

    it('says a row as the sheet numbers it, without a thousands separator, so that it is the row the person looks for', async () => {
      checkImport.mockReturnValue(of(reading({ remarks: [remark(12345, 'check', 'It was put under 8476.', '847635')], remarksTotal: 1 })));
      await open();

      await choose();

      const toLook = [...dialog().querySelectorAll('ul[aria-label="Rows to look at"] li')].map((item) => textOf(item));
      expect(toLook).toEqual(['Check Row 12345, 847635: It was put under 8476.']);
    });

    it('keeps what was only noted in a part that is shut until it is asked for', async () => {
      checkImport.mockReturnValue(of(reading({ remarks, remarksTotal: 4 })));
      await open();

      await choose();

      expect(hasText('Noted (2)')).toBe(true);
      const noted = [...dialog().querySelectorAll('ul[aria-label="Rows that were noted"] li')].map((item) => textOf(item));
      expect(noted).toEqual(['Row 4, 160508: Item 160508 was added.', 'Row 3, 91000030: A name was tidied.']);
      expect(dialog().querySelector('details')?.open).toBe(false);
    });

    it('says how many remarks there are that the server did not send', async () => {
      checkImport.mockReturnValue(of(reading({ remarks: [remark(2, 'warning', 'No vendor number.')], remarksTotal: 201 })));
      await open();

      await choose();

      expect(hasText('And 200 more that are not listed here.')).toBe(true);
    });

    it('says nothing of remarks when there are none', async () => {
      await open();

      await choose();

      expect(hasText('To look at')).toBe(false);
      expect(hasText('Noted')).toBe(false);
      expect(hasText('more that are not listed here')).toBe(false);
    });
  });

  describe('importing it', () => {
    it('sends the file again, saved this time, and closes with what was done, saying it in a toast', async () => {
      doImport.mockReturnValue(of(reading({ committed: true })));
      const ref = await open();
      const file = workbook();
      await choose(file);

      importNow();
      const done = await lastValueFrom(ref.closed);

      expect(doImport).toHaveBeenCalledExactlyOnceWith(file, '');
      expect(done).toMatchObject({ committed: true });
      expect(toasts()).toContain('Approved vendor list imported: 1,462 suppliers, 5,679 manufacturers, 30 items added.');
    });

    it('says what the server saved, in the singular too, and not what the check said it would', async () => {
      doImport.mockReturnValue(of(reading({ committed: true, suppliers: { added: 1, existing: 0 }, manufacturers: { added: 1, existing: 0 }, items: { added: 1, existing: 0 } })));
      const ref = await open();
      await choose();

      importNow();
      await lastValueFrom(ref.closed);

      expect(toasts()).toContain('Approved vendor list imported: 1 supplier, 1 manufacturer, 1 item added.');
    });

    it('does nothing while the file is still being read, and says to wait', async () => {
      checkImport.mockReturnValue(new Subject<SupplierImportResult>());
      await open();
      chooseFile(dialog(), workbook());
      await vi.waitFor(() => expect(hasText('Reading the file…')).toBe(true));

      importNow();

      await vi.waitFor(() => expect(hasText('The file is still being read.')).toBe(true));
      expect(doImport).not.toHaveBeenCalled();
    });

    it('stays open with the server\'s words when it refuses the import, and can be tried again', async () => {
      doImport.mockReturnValueOnce(refusal(403, 'auth.permission_denied', 'You may not add suppliers.'));
      await open();
      await choose();

      importNow();

      await vi.waitFor(() => expect(hasText('You may not add suppliers.')).toBe(true));
      expect(dialog()).toBeTruthy();
      expect(footer()).toEqual(['Cancel', 'Import']);

      doImport.mockReturnValue(of(reading({ committed: true })));
      importNow();
      await vi.waitFor(() => expect(doImport).toHaveBeenCalledTimes(2));
    });

    it('puts what the server says about the file beside the file', async () => {
      doImport.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 400, error: { code: 'validation_failed', errors: { file: ['The file is not an Excel file.'] } } })));
      await open();
      await choose();

      importNow();

      await vi.waitFor(() => expect(hasText('The file is not an Excel file.')).toBe(true));
      expect(dialog().querySelector('erp-file-upload [data-invalid]')).not.toBeNull();
    });

    it('says in the server\'s words that something changed meanwhile and nothing was saved, and reads the file again so that it says what it would do now', async () => {
      doImport.mockReturnValueOnce(refusal(409, 'supplier_import.changed_meanwhile', 'Something changed while the list was being saved, so nothing was saved. Check it again.'));
      await open();
      await choose();
      expect(checkImport).toHaveBeenCalledTimes(1);

      importNow();

      await vi.waitFor(() => expect(hasText('Something changed while the list was being saved, so nothing was saved. Check it again.')).toBe(true));
      await vi.waitFor(() => expect(checkImport).toHaveBeenCalledTimes(2));
      expect(dialog()).toBeTruthy();
    });

    it('says that no branch is selected in the server\'s words, and keeps the window', async () => {
      doImport.mockReturnValueOnce(refusal(400, 'context.branch_required', 'Choose a branch first: the suppliers are added to it.'));
      await open();
      await choose();

      importNow();

      await vi.waitFor(() => expect(hasText('Choose a branch first: the suppliers are added to it.')).toBe(true));
    });
  });

  describe('a file that cannot be read', () => {
    it('says why in the server\'s own words, refuses Import, and goes on with another file', async () => {
      checkImport.mockReturnValueOnce(refusal(400, 'supplier_import.layout_unknown', 'The first row must hold the headings of an approved vendor list.'));
      await open();

      await choose(workbook('wrong.xlsx'), 'The file could not be read');

      expect(hasText('The first row must hold the headings of an approved vendor list.')).toBe(true);
      importNow();
      await vi.waitFor(() => expect(hasText('This file cannot be imported. Choose another.')).toBe(true));
      expect(doImport).not.toHaveBeenCalled();

      checkImport.mockReturnValue(of(reading()));
      chooseFile(dialog(), workbook('right.xlsx'));
      await vi.waitFor(() => expect(hasText('21,521 rows read')).toBe(true));
      expect(hasText('The file could not be read')).toBe(false);
    });

    it('prefers the words about the file when the server gives them', async () => {
      checkImport.mockReturnValueOnce(
        throwError(() => new HttpErrorResponse({ status: 400, error: { code: 'validation_failed', detail: 'Something was wrong.', errors: { file: ['The file is too large.'] } } })),
      );
      await open();

      await choose(workbook(), 'The file could not be read');

      expect(hasText('The file is too large.')).toBe(true);
    });

    it('says the words of the server for a refusal that is not about the file', async () => {
      checkImport.mockReturnValueOnce(refusal(403, 'auth.permission_denied', 'You may not add suppliers.'));
      await open();

      await choose(workbook(), 'The file could not be read');

      expect(hasText('You may not add suppliers.')).toBe(true);
    });
  });

  describe('accessibility', () => {
    it('has no violations when it asks for the file', async () => {
      leftOut.mockReturnValue(of(['91010452']));
      await open();
      await vi.waitFor(() => expect(leaveOutBox().value).toBe('91010452'));

      await expectNoAxeViolations(dialog());
    });

    it('has no violations with what it found, the rows to look at, and what was noted', async () => {
      checkImport.mockReturnValue(
        of(reading({ rowsRefused: 1, remarks: [remark(7, 'warning', 'No vendor number.', '91000020'), remark(9, 'check', 'Put under 2010.', '29010420'), remark(4, 'info', 'Tidied.')], remarksTotal: 5 })),
      );
      await open();
      await choose();

      await expectNoAxeViolations(dialog());
    });

    it('has no violations when nothing would be added', async () => {
      checkImport.mockReturnValue(of(NOTHING_NEW));
      await open();
      await choose();

      await expectNoAxeViolations(dialog());
    });

    it('has no violations when the file could not be read', async () => {
      checkImport.mockReturnValue(refusal(400, 'supplier_import.layout_unknown', 'The first row must hold the headings.'));
      await open();
      await choose(workbook(), 'The file could not be read');

      await expectNoAxeViolations(dialog());
    });
  });
});
