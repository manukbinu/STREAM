import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ModalService, NotificationService } from '@erp/ui';
import { Observable, Subject, lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { chooseFile } from '../../../../testing/images';
import { ProductGroupImportDialog } from './product-group-import-dialog';
import type { ProductGroupImportRemark, ProductGroupImportResult } from './product-group-models';
import { ProductGroupsApi } from './product-groups-api';

const reading = (overrides: Partial<ProductGroupImportResult> = {}): ProductGroupImportResult => ({
  committed: false,
  rowsRead: 12,
  main: 2,
  sub: 3,
  product: 7,
  added: 9,
  changed: 1,
  unchanged: 2,
  refused: 0,
  notInFile: 0,
  remarks: [],
  remarksTotal: 0,
  ...overrides,
});

const remark = (row: number, severity: ProductGroupImportRemark['severity'], message: string, number: string | null = null): ProductGroupImportRemark => ({
  row,
  number,
  code: `product_group_import.${severity}`,
  severity,
  message,
});

const workbook = (name = 'groups.xlsx') => new File(['xlsx'], name, { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });
const refusal = (status: number, code: string, detail: string) => throwError(() => new HttpErrorResponse({ status, error: { code, detail } }));

describe('ProductGroupImportDialog', () => {
  const checkImport = vi.fn<ProductGroupsApi['checkImport']>();
  const doImport = vi.fn<ProductGroupsApi['import']>();

  beforeEach(() => {
    checkImport.mockReset().mockReturnValue(of(reading()));
    doImport.mockReset().mockReturnValue(of(reading({ committed: true })));
    TestBed.configureTestingModule({ providers: [{ provide: ProductGroupsApi, useValue: { checkImport, import: doImport } }] });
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

  async function open() {
    const ref = TestBed.inject(ModalService).open<ProductGroupImportDialog, ProductGroupImportResult>(ProductGroupImportDialog, { title: 'Import product groups', mode: 'create', size: 'auto' });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  /** Chooses a file and waits until the window has said what it found. */
  async function choose(file = workbook(), until = 'rows read') {
    chooseFile(dialog(), file);
    await vi.waitFor(() => expect(hasText(until)).toBe(true));
  }

  const importNow = () => buttonByName(dialog(), 'Import').click();

  describe('what it asks for', () => {
    it('asks for an Excel file, says that nothing is saved until Import is pressed, and has Import as its primary button', async () => {
      await open();

      expect(hasText('Import product groups')).toBe(true);
      expect(hasText('Excel file')).toBe(true);
      expect(hasText('nothing is saved until you press Import')).toBe(true);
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

  describe('reading the file', () => {
    it('reads the file as soon as it is chosen, and says what importing it would do, without saving anything', async () => {
      await open();
      const file = workbook();

      await choose(file);

      expect(checkImport).toHaveBeenCalledExactlyOnceWith(file);
      expect(doImport).not.toHaveBeenCalled();
      expect(hasText('Ready to import')).toBe(true);
      expect(hasText('12 rows read: 2 main groups, 3 sub groups, 7 product groups.')).toBe(true);
      expect(hasText('9 will be added, 1 changed, 2 are already the same, 0 cannot be loaded.')).toBe(true);
    });

    it('says a thousand with a separator', async () => {
      checkImport.mockReturnValue(of(reading({ rowsRead: 1234, main: 1, sub: 1, product: 1232, added: 1, changed: 1, unchanged: 1230, refused: 1 })));
      await open();

      await choose();

      expect(hasText('1,234 rows read: 1 main group, 1 sub group, 1,232 product groups.')).toBe(true);
      expect(hasText('1 will be added, 1 changed, 1,230 are already the same, 1 cannot be loaded.')).toBe(true);
    });

    it('says one in the singular', async () => {
      checkImport.mockReturnValue(of(reading({ rowsRead: 1, main: 1, sub: 0, product: 0, added: 0, changed: 0, unchanged: 1 })));
      await open();

      await choose(workbook(), '1 row read');

      expect(hasText('1 row read: 1 main group, 0 sub groups, 0 product groups.')).toBe(true);
      expect(hasText('1 is already the same')).toBe(true);
    });

    it('says it is reading while it takes, and what it found when it is done', async () => {
      const answer = new Subject<ProductGroupImportResult>();
      checkImport.mockReturnValue(answer);
      await open();

      chooseFile(dialog(), workbook());
      await vi.waitFor(() => expect(hasText('Reading the file…')).toBe(true));
      expect(hasText('rows read')).toBe(false);

      answer.next(reading());
      answer.complete();

      await vi.waitFor(() => expect(hasText('12 rows read')).toBe(true));
      expect(hasText('Reading the file…')).toBe(false);
    });

    it('puts an earlier reading aside when another file is chosen: only the last file is what is imported', async () => {
      const first = new Subject<ProductGroupImportResult>();
      let cancelled = false;
      checkImport.mockImplementationOnce(() => new Observable((subscriber) => {
        first.subscribe(subscriber);
        return () => (cancelled = true);
      }));
      await open();
      chooseFile(dialog(), workbook('first.xlsx'));
      await vi.waitFor(() => expect(hasText('Reading the file…')).toBe(true));

      checkImport.mockReturnValue(of(reading({ rowsRead: 5, main: 1, sub: 1, product: 3, added: 5, changed: 0, unchanged: 0 })));
      chooseFile(dialog(), workbook('second.xlsx'));
      await vi.waitFor(() => expect(hasText('5 rows read')).toBe(true));
      first.next(reading({ rowsRead: 99 }));

      expect(cancelled).toBe(true);
      expect(hasText('99 rows read')).toBe(false);
      expect(checkImport).toHaveBeenCalledTimes(2);
    });

    it('says the groups of the company that the file does not list, and that they are left as they are', async () => {
      checkImport.mockReturnValue(of(reading({ notInFile: 12 })));
      await open();

      await choose();

      expect(hasText('12 groups in the system are not in the file; they are left as they are.')).toBe(true);
    });

    it('says plainly that nothing would change when all of it is there already, and does not import it', async () => {
      checkImport.mockReturnValue(of(reading({ added: 0, changed: 0, unchanged: 12 })));
      await open();
      await choose();

      expect(hasText('Nothing to import')).toBe(true);
      importNow();

      await vi.waitFor(() => expect(hasText('There is nothing in this file to import.')).toBe(true));
      expect(doImport).not.toHaveBeenCalled();
    });
  });

  describe('what it says to look at', () => {
    const remarks = [
      remark(4, 'info', 'The description was tidied.', '1010'),
      remark(9, 'check', 'It was put under 2010, which its number starts with.', '201010'),
      remark(7, 'warning', 'The number is in the file twice.', '1010'),
      remark(3, 'info', 'A space was left out.', '10'),
    ];

    it('lists the rows to look at, the rows that cannot be loaded first, each with its row and number', async () => {
      checkImport.mockReturnValue(of(reading({ refused: 1, remarks, remarksTotal: 4 })));
      await open();

      await choose();

      const toLook = [...dialog().querySelectorAll('ul[aria-label="Rows to look at"] li')].map((item) => textOf(item));
      expect(toLook).toEqual(['Warning Row 7, 1010: The number is in the file twice.', 'Check Row 9, 201010: It was put under 2010, which its number starts with.']);
      expect(hasText('To look at')).toBe(true);
    });

    it('says a row as the sheet numbers it, without a thousands separator, so that it is the row the person looks for', async () => {
      checkImport.mockReturnValue(of(reading({ remarks: [remark(1477, 'check', 'It was put under 8476.', '847635')], remarksTotal: 1 })));
      await open();

      await choose();

      const toLook = [...dialog().querySelectorAll('ul[aria-label="Rows to look at"] li')].map((item) => textOf(item));
      expect(toLook).toEqual(['Check Row 1477, 847635: It was put under 8476.']);
    });

    it('keeps what was only noted in a part that is shut until it is asked for', async () => {
      checkImport.mockReturnValue(of(reading({ remarks, remarksTotal: 4 })));
      await open();

      await choose();

      expect(hasText('Noted (2)')).toBe(true);
      const noted = [...dialog().querySelectorAll('ul[aria-label="Rows that were noted"] li')].map((item) => textOf(item));
      expect(noted).toEqual(['Row 4, 1010: The description was tidied.', 'Row 3, 10: A space was left out.']);
      expect(dialog().querySelector('details')?.open).toBe(false);
    });

    it('says how many remarks there are that the server did not send', async () => {
      checkImport.mockReturnValue(of(reading({ remarks: [remark(2, 'warning', 'No description.')], remarksTotal: 41 })));
      await open();

      await choose();

      expect(hasText('And 40 more that are not listed here.')).toBe(true);
    });

    it('says nothing of remarks when there are none', async () => {
      await open();

      await choose();

      expect(hasText('To look at')).toBe(false);
      expect(hasText('Noted')).toBe(false);
    });

    it('is a warning when a row cannot be loaded, and good news only when nothing is wrong', async () => {
      checkImport.mockReturnValue(of(reading({ refused: 1, remarks: [remark(7, 'warning', 'No description.')], remarksTotal: 1 })));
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

  describe('importing it', () => {
    it('sends the file again, saved this time, and closes with what was done, saying it in a toast', async () => {
      doImport.mockReturnValue(of(reading({ committed: true, added: 9, changed: 1, refused: 2 })));
      const ref = await open();
      const file = workbook();
      await choose(file);

      importNow();
      const done = await lastValueFrom(ref.closed);

      expect(doImport).toHaveBeenCalledExactlyOnceWith(file);
      expect(done).toMatchObject({ committed: true, added: 9, changed: 1 });
      expect(toasts()).toContain('Product groups imported: 9 added, 1 changed. 2 rows could not be loaded.');
    });

    it('does nothing while the file is still being read, and says to wait', async () => {
      checkImport.mockReturnValue(new Subject<ProductGroupImportResult>());
      await open();
      chooseFile(dialog(), workbook());
      await vi.waitFor(() => expect(hasText('Reading the file…')).toBe(true));

      importNow();

      await vi.waitFor(() => expect(hasText('The file is still being read.')).toBe(true));
      expect(doImport).not.toHaveBeenCalled();
    });

    it('stays open with the server\'s words when it refuses the import, and can be tried again', async () => {
      doImport.mockReturnValueOnce(refusal(403, 'auth.permission_denied', 'You may not change product groups.'));
      await open();
      await choose();

      importNow();

      await vi.waitFor(() => expect(hasText('You may not change product groups.')).toBe(true));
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
  });

  describe('a file that cannot be read', () => {
    it('says why in the server\'s own words, refuses Import, and goes on with another file', async () => {
      checkImport.mockReturnValueOnce(refusal(400, 'product_group_import.layout_unknown', 'The first row must hold the headings of a product group list.'));
      await open();

      await choose(workbook('wrong.xlsx'), 'The file could not be read');

      expect(hasText('The first row must hold the headings of a product group list.')).toBe(true);
      importNow();
      await vi.waitFor(() => expect(hasText('This file cannot be imported. Choose another.')).toBe(true));
      expect(doImport).not.toHaveBeenCalled();

      checkImport.mockReturnValue(of(reading()));
      chooseFile(dialog(), workbook('right.xlsx'));
      await vi.waitFor(() => expect(hasText('12 rows read')).toBe(true));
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
  });

  describe('accessibility', () => {
    it('has no violations when it asks for the file', async () => {
      await open();

      await expectNoAxeViolations(dialog());
    });

    it('has no violations with what it found, the rows to look at, and what was noted', async () => {
      checkImport.mockReturnValue(
        of(reading({ refused: 1, notInFile: 3, remarks: [remark(7, 'warning', 'The number is in the file twice.', '1010'), remark(9, 'check', 'Put under 2010.', '201010'), remark(4, 'info', 'Tidied.')], remarksTotal: 5 })),
      );
      await open();
      await choose();

      await expectNoAxeViolations(dialog());
    });

    it('has no violations when the file could not be read', async () => {
      checkImport.mockReturnValue(refusal(400, 'product_group_import.layout_unknown', 'The first row must hold the headings.'));
      await open();
      await choose(workbook(), 'The file could not be read');

      await expectNoAxeViolations(dialog());
    });
  });
});
