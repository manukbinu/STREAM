import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators, type ValidationErrors } from '@angular/forms';
import { ApiError } from '@erp/core';
import {
  Alert,
  DataCell,
  DataColumn,
  DataTable,
  Disclosure,
  FileUpload,
  FormGrid,
  FormModal,
  NotificationService,
  Spinner,
  StatusBadge,
  Textarea,
  provideValidationMessages,
  type FormSaveResult,
} from '@erp/ui';
import { Subject, catchError, debounce, firstValueFrom, map, merge, of, switchMap, tap, timer } from 'rxjs';
import type { ImportCount, SupplierImportRemark, SupplierImportResult } from './supplier-models';
import { SuppliersApi } from './suppliers-api';

/** What an approved vendor list is kept in: an Excel workbook of either format. */
export const IMPORT_FILE_ACCEPT = '.xlsx,.xls';

/** How long after the last change to the vendors to leave out the file is read again: the person is typing a list of numbers. */
export const LEAVE_OUT_PAUSE_MS = 600;

const NUMBER = new Intl.NumberFormat('en-US');
const n = (value: number): string => NUMBER.format(value);
/** "1 row", "1,462 rows". */
const count = (value: number, one: string): string => `${n(value)} ${value === 1 ? one : `${one}s`}`;

/** Where the reading of the chosen file stands. The window asks the server as soon as a file is chosen, and says what importing it would do. */
type Check =
  | { readonly phase: 'idle' }
  | { readonly phase: 'checking' }
  | { readonly phase: 'done'; readonly result: SupplierImportResult }
  | { readonly phase: 'failed'; readonly message: string };

const IDLE: Check = { phase: 'idle' };
const CHECKING: Check = { phase: 'checking' };

/** One kind of record the file holds: what it is called, and how many importing it adds and how many are there already. */
interface CountRow {
  readonly key: string;
  readonly what: string;
  readonly count: ImportCount;
}

/** Why the server would not take a file, in its own words. */
function fileRefusal(error: unknown): string {
  const failure = ApiError.from(error);
  return failure.fieldErrors['file']?.[0] ?? failure.message;
}

/** What the server refused, as the window shows it: the words go beside the file when they are about it, and above the form otherwise. */
function refusal(error: unknown): FormSaveResult<SupplierImportResult> {
  const failure = ApiError.from(error);
  return Object.keys(failure.fieldErrors).length > 0 ? { ok: false, fieldErrors: failure.fieldErrors } : { ok: false, message: failure.message };
}

/** What was done, for the toast: every number is what the server saved, not what the check said it would. */
function doneText(result: SupplierImportResult): string {
  return `Approved vendor list imported: ${count(result.suppliers.added, 'supplier')}, ${count(result.manufacturers.added, 'manufacturer')}, ${count(result.items.added, 'item')} added.`;
}

/** Whether importing the list would add anything at all: a supplier, a manufacturer, an item, or any of what links them. */
const somethingToAdd = (found: SupplierImportResult): boolean =>
  [found.suppliers, found.manufacturers, found.items, found.itemSuppliers, found.supplierManufacturers, found.approvals, found.itemManufacturers, found.supplierGroups].some((each) => each.added > 0);

/**
 * Imports ADNOC's approved vendor list, or one of the same layout, from Excel: its vendors become suppliers (a vendor's number is the supplier's ID), its manufacturers
 * are added as suppliers of the Manufacturer category (a manufacturer's number is its supplier ID, and a vendor that is also a manufacturer is one supplier), its product group numbers are the items (an item the company lacks is added, under the sub group its number starts with), and
 * which manufacturers each supplier is approved for on each item is kept with them. An item also gets the manufacturers the list names for it (an item may have several), and a supplier the
 * groups the list says it deals in; those links are counted like the rest. As soon as a file is chosen it is sent to be read, and the window says what importing it would do: how
 * many suppliers, manufacturers and items, and how many links, it would add and how many are there already, which rows are left out or cannot be loaded, and what is to be looked at
 * (nothing is saved by the reading). Import then saves it. It only adds: what the company has already is never changed, switched on or off, or deleted, so importing a list again
 * adds nothing.
 *
 * "Vendors to leave out" holds the vendor numbers whose rows are not loaded: the company's own vendor number belongs there, so that what it is approved for loads nothing. The numbers
 * the company left out last time are put there when the window opens. The file is read again, after a short pause, whenever they change, so that what the window says is always about
 * what Import would do.
 *
 * Import does nothing until the reading has said there is something to add: pressed before that, it says so above the form. A file that cannot be read (not an Excel file, another
 * layout, too large, or too long to read) is said in an alert, and another can be chosen. The words are the server's.
 */
@Component({
  selector: 'erp-supplier-import-dialog',
  imports: [ReactiveFormsModule, Alert, DataCell, DataColumn, DataTable, Disclosure, FileUpload, FormGrid, FormModal, Spinner, StatusBadge, Textarea],
  providers: [provideValidationMessages({ unchecked: (error) => (typeof error === 'string' ? error : 'Let the file be read first.') })],
  templateUrl: './supplier-import-dialog.html',
  styleUrl: './supplier-import-dialog.scss',
})
export class SupplierImportDialog {
  private readonly api = inject(SuppliersApi);
  private readonly notifications = inject(NotificationService);

  protected readonly accept = IMPORT_FILE_ACCEPT;
  protected readonly check = signal<Check>(IDLE);
  /** The import was refused because something changed meanwhile: the file is read again, so that the person sees what it would do now. */
  private readonly again = new Subject<void>();

  protected readonly form = new FormGroup(
    {
      file: new FormControl<File | null>(null, { validators: [Validators.required] }),
      leaveOut: new FormControl('', { nonNullable: true }),
    },
    // Import is for a file that has been read and has something to add. The file's own `required` says "choose a file".
    { validators: [() => this.verdict()] },
  );

  protected readonly checking = computed(() => this.check().phase === 'checking');
  protected readonly failure = computed(() => {
    const check = this.check();
    return check.phase === 'failed' ? check.message : null;
  });
  protected readonly result = computed(() => {
    const check = this.check();
    return check.phase === 'done' ? check.result : null;
  });

  /** Nothing in the file would add anything: all of it is there already, left out, or cannot be loaded. */
  protected readonly nothingToDo = computed(() => {
    const found = this.result();
    return found !== null && !somethingToAdd(found);
  });
  /** Success when there is something to add and nothing to look at, a warning when a row cannot be loaded or is to be checked, and plain information when nothing would be added. */
  protected readonly tone = computed(() => {
    const found = this.result();
    if (found !== null && (found.rowsRefused > 0 || found.remarks.some((remark) => remark.severity !== 'info'))) {
      return 'warning' as const;
    }
    return this.nothingToDo() ? ('info' as const) : ('success' as const);
  });
  protected readonly heading = computed(() => (this.nothingToDo() ? 'Nothing to add' : 'Ready to import'));

  /** What the file holds, kind by kind: how many importing it adds, and how many are there already. */
  protected readonly counts = computed<readonly CountRow[]>(() => {
    const found = this.result();
    return found === null
      ? []
      : [
          { key: 'suppliers', what: 'Suppliers', count: found.suppliers },
          { key: 'manufacturers', what: 'Manufacturers (suppliers of the Manufacturer category)', count: found.manufacturers },
          { key: 'items', what: 'Items', count: found.items },
          { key: 'itemSuppliers', what: 'Suppliers named for an item', count: found.itemSuppliers },
          { key: 'itemManufacturers', what: 'Manufacturers named for an item', count: found.itemManufacturers },
          { key: 'supplierManufacturers', what: 'Manufacturers a supplier deals in', count: found.supplierManufacturers },
          { key: 'supplierGroups', what: 'Groups a supplier deals in', count: found.supplierGroups },
          { key: 'approvals', what: 'What a supplier is approved for on an item', count: found.approvals },
        ];
  });
  protected readonly rowKey = (row: CountRow): string => row.key;
  protected readonly added = (row: CountRow): string => n(row.count.added);
  protected readonly existing = (row: CountRow): string => n(row.count.existing);

  /** What the file said to look at, the rows that cannot be loaded first, and what it only noted. */
  protected readonly toLook = computed(() =>
    this.remarksOf((remark) => remark.severity !== 'info').sort((a, b) => Number(b.severity === 'warning') - Number(a.severity === 'warning') || a.row - b.row),
  );
  protected readonly noted = computed(() => this.remarksOf((remark) => remark.severity === 'info'));
  /** Remarks there are that the server did not send (it sends the first of them). */
  protected readonly unsent = computed(() => {
    const found = this.result();
    return found === null ? 0 : Math.max(0, found.remarksTotal - found.remarks.length);
  });

  constructor() {
    // What the company left out last time is offered again, unless the person has already typed something of their own. (Having no answer is no harm: the box stays empty.)
    this.api
      .leftOut()
      .pipe(
        catchError(() => of<readonly string[]>([])),
        takeUntilDestroyed(),
      )
      .subscribe((vendors) => {
        const box = this.form.controls.leaveOut;
        if (vendors.length > 0 && box.pristine && box.value === '') {
          box.setValue(vendors.join('\n'));
        }
      });

    const { file, leaveOut } = this.form.controls;
    // A file is read as soon as it is chosen, and again once the person has stopped changing the vendors to leave out; choosing another (or taking it away) puts the earlier
    // reading aside, answered or not. Whatever the person changes, the reading in view is not about what is on screen until it is read again, so Import waits for it.
    merge(
      file.valueChanges.pipe(map(() => 'file' as const)),
      this.again.pipe(map(() => 'file' as const)),
      leaveOut.valueChanges.pipe(map(() => 'vendors' as const)),
    )
      .pipe(
        tap(() => {
          this.check.set(file.value === null ? IDLE : CHECKING);
          // What the window says of itself is read again at once: a change to the file or the numbers does it after this, but a refused import does not.
          this.form.updateValueAndValidity({ emitEvent: false });
        }),
        debounce((reason) => (reason === 'vendors' ? timer(LEAVE_OUT_PAUSE_MS) : of(0))),
        switchMap(() =>
          file.value === null
            ? of(null)
            : this.api.checkImport(file.value, leaveOut.value).pipe(
                map((result): Check => ({ phase: 'done', result })),
                catchError((error: unknown) => of<Check>({ phase: 'failed', message: fileRefusal(error) })),
              ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((outcome) => {
        if (outcome !== null) {
          this.check.set(outcome);
          this.form.updateValueAndValidity();
        }
      });
  }

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<SupplierImportResult>> => {
    try {
      const result = await firstValueFrom(this.api.import(value.file as File, value.leaveOut));
      this.notifications.success(doneText(result));
      return { ok: true, value: result };
    } catch (error) {
      if (ApiError.from(error).code === 'supplier_import.changed_meanwhile') {
        // The server saved nothing and says so, in words; what the file would do now is read again.
        this.again.next();
      }
      return refusal(error);
    }
  };

  protected readonly readLine = (found: SupplierImportResult): string =>
    `${count(found.rowsRead, 'row')} read: ${n(found.rowsLeftOut)} left out, ${n(found.rowsRefused)} cannot be loaded.`;

  /** Where a remark is about: "Row 14, 91000020:". */
  protected readonly where = (remark: SupplierImportRemark): string => `Row ${remark.row}${remark.number === null ? '' : `, ${remark.number}`}:`;

  private remarksOf(wanted: (remark: SupplierImportRemark) => boolean): SupplierImportRemark[] {
    return [...(this.result()?.remarks ?? [])].filter(wanted);
  }

  /** What is wrong with the window as a whole: the file has not been read, could not be, or has nothing to add. Said above the form when Import is pressed. */
  private verdict(): ValidationErrors | null {
    const check = this.check();
    switch (check.phase) {
      case 'idle':
        return null;
      case 'checking':
        return { unchecked: 'The file is still being read. Press Import when the window says what it will do.' };
      case 'failed':
        return { unchecked: 'This file cannot be imported. Choose another.' };
      case 'done':
        return somethingToAdd(check.result) ? null : { unchecked: 'There is nothing in this file to add.' };
    }
  }
}
