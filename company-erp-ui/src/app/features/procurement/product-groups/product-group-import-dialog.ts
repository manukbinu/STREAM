import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators, type ValidationErrors } from '@angular/forms';
import { ApiError } from '@erp/core';
import { Alert, Disclosure, FileUpload, FormGrid, FormModal, NotificationService, Spinner, StatusBadge, provideValidationMessages, type FormSaveResult } from '@erp/ui';
import { catchError, firstValueFrom, map, of, switchMap, tap } from 'rxjs';
import type { ProductGroupImportRemark, ProductGroupImportResult } from './product-group-models';
import { ProductGroupsApi } from './product-groups-api';

/** What a list of product groups is kept in: an Excel workbook of either format. */
export const IMPORT_FILE_ACCEPT = '.xlsx,.xls';

const NUMBER = new Intl.NumberFormat('en-US');
const n = (value: number): string => NUMBER.format(value);
/** "1 row", "1,482 rows". */
const count = (value: number, one: string): string => `${n(value)} ${value === 1 ? one : `${one}s`}`;

/** Where the reading of the chosen file stands. The window asks the server as soon as a file is chosen, and says what importing it would do. */
type Check =
  | { readonly phase: 'idle' }
  | { readonly phase: 'checking' }
  | { readonly phase: 'done'; readonly result: ProductGroupImportResult }
  | { readonly phase: 'failed'; readonly message: string };

const IDLE: Check = { phase: 'idle' };
const CHECKING: Check = { phase: 'checking' };

/** Why the server would not take a file, in its own words. */
function fileRefusal(error: unknown): string {
  const failure = ApiError.from(error);
  return failure.fieldErrors['file']?.[0] ?? failure.message;
}

/** What the server refused, as the window shows it: the words go beside the file when they are about it, and above the form otherwise. */
function refusal(error: unknown): FormSaveResult<ProductGroupImportResult> {
  const failure = ApiError.from(error);
  return Object.keys(failure.fieldErrors).length > 0 ? { ok: false, fieldErrors: failure.fieldErrors } : { ok: false, message: failure.message };
}

/** What was done, for the toast: every number is what the server saved, not what the check said it would. */
function doneText(result: ProductGroupImportResult): string {
  const left = result.refused > 0 ? ` ${count(result.refused, 'row')} could not be loaded.` : '';
  return `Product groups imported: ${n(result.added)} added, ${n(result.changed)} changed.${left}`;
}

/**
 * Imports an Excel list of product groups. As soon as a file is chosen it is sent to be read, and the window says what importing it would do: how many groups of
 * each kind it holds, how many are new, how many differ from what the company has, how many are the same, and which rows cannot be loaded or are to be looked at
 * (nothing is saved by the reading). Import then saves it: the groups the file has and the company lacks are added and the ones it says otherwise about are changed;
 * nothing is deleted, and a group the file does not list is left as it is. Importing a list again adds nothing.
 *
 * Import does nothing until the reading has said there is something to import: pressed before that, it says so above the form. A file that cannot be read
 * (not an Excel file, another layout, too large, or too long to read) is said in an alert, and another can be chosen. The words are the server's.
 */
@Component({
  selector: 'erp-product-group-import-dialog',
  imports: [ReactiveFormsModule, Alert, Disclosure, FileUpload, FormGrid, FormModal, Spinner, StatusBadge],
  providers: [provideValidationMessages({ unchecked: (error) => (typeof error === 'string' ? error : 'Let the file be read first.') })],
  templateUrl: './product-group-import-dialog.html',
  styleUrl: './product-group-import-dialog.scss',
})
export class ProductGroupImportDialog {
  private readonly api = inject(ProductGroupsApi);
  private readonly notifications = inject(NotificationService);

  protected readonly accept = IMPORT_FILE_ACCEPT;
  protected readonly check = signal<Check>(IDLE);

  protected readonly form = new FormGroup(
    { file: new FormControl<File | null>(null, { validators: [Validators.required] }) },
    // Import is for a file that has been read and has something to import. The file's own `required` says "choose a file".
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

  /** Nothing in the file would change anything: all of it is there already, or none of it can be loaded. */
  protected readonly nothingToDo = computed(() => {
    const found = this.result();
    return found !== null && found.added + found.changed === 0;
  });
  /** Success when there is something to load and nothing to look at, a warning when a row cannot be loaded or is to be checked, and plain information when nothing would change. */
  protected readonly tone = computed(() => {
    const found = this.result();
    if (found !== null && (found.refused > 0 || found.remarks.some((remark) => remark.severity !== 'info'))) {
      return 'warning' as const;
    }
    return this.nothingToDo() ? ('info' as const) : ('success' as const);
  });
  protected readonly heading = computed(() => (this.nothingToDo() ? 'Nothing to import' : 'Ready to import'));

  /** What the file said to look at, the rows that cannot be loaded first, and what it only noted. */
  protected readonly toLook = computed(() => this.remarksOf((remark) => remark.severity !== 'info').sort((a, b) => Number(b.severity === 'warning') - Number(a.severity === 'warning') || a.row - b.row));
  protected readonly noted = computed(() => this.remarksOf((remark) => remark.severity === 'info'));
  /** Remarks there are that the server did not send (it sends the first of them). */
  protected readonly unsent = computed(() => {
    const found = this.result();
    return found === null ? 0 : Math.max(0, found.remarksTotal - found.remarks.length);
  });

  constructor() {
    // A file is read as soon as it is chosen; choosing another (or taking it away) puts the earlier reading aside, answered or not.
    this.form.controls.file.valueChanges
      .pipe(
        tap((file) => this.check.set(file === null ? IDLE : CHECKING)),
        switchMap((file) =>
          file === null
            ? of(null)
            : this.api.checkImport(file).pipe(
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

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<ProductGroupImportResult>> => {
    try {
      const result = await firstValueFrom(this.api.import(value.file as File));
      this.notifications.success(doneText(result));
      return { ok: true, value: result };
    } catch (error) {
      return refusal(error);
    }
  };

  protected readonly readLine = (found: ProductGroupImportResult): string =>
    `${count(found.rowsRead, 'row')} read: ${count(found.main, 'main group')}, ${count(found.sub, 'sub group')}, ${count(found.product, 'product group')}.`;

  protected readonly planLine = (found: ProductGroupImportResult): string =>
    `${n(found.added)} will be added, ${n(found.changed)} changed, ${n(found.unchanged)} ${found.unchanged === 1 ? 'is' : 'are'} already the same, ${n(found.refused)} cannot be loaded.`;

  protected readonly leftLine = (found: ProductGroupImportResult): string =>
    found.notInFile === 1
      ? '1 group in the system is not in the file; it is left as it is.'
      : `${n(found.notInFile)} groups in the system are not in the file; they are left as they are.`;

  /** Where a remark is about: "Row 14, 101010:". */
  protected readonly where = (remark: ProductGroupImportRemark): string => `Row ${remark.row}${remark.number === null ? '' : `, ${remark.number}`}:`;

  private remarksOf(wanted: (remark: ProductGroupImportRemark) => boolean): ProductGroupImportRemark[] {
    return [...(this.result()?.remarks ?? [])].filter(wanted);
  }

  /** What is wrong with the window as a whole: the file has not been read, could not be, or has nothing to import. Said above the form when Import is pressed. */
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
        return check.result.added + check.result.changed > 0 ? null : { unchecked: 'There is nothing in this file to import.' };
    }
  }
}
