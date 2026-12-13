import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiError } from '@erp/core';
import { Alert, FileUpload, FormGrid, FormModal, Select, Spinner, type FormSaveResult, type SelectOption } from '@erp/ui';
import { catchError, firstValueFrom, map, of } from 'rxjs';
import { fileRefusal } from '../record-parts/file-refusal';
import { RFQ_FILE_ACCEPT } from './rfq-files';
import type { CustomerChoice, RfqImportDetail } from './rfq-models';
import { RfqsApi } from './rfqs-api';

/** How long the window waits before it asks again how a slow reading is going. */
export const READING_POLL_MS = 2000;

/** How long it keeps asking: a reading by the AI reader can take a minute or more, and is not waited for for ever. */
export const READING_MAX_MS = 5 * 60_000;

/** At most the customer's PDF and their Excel sheet: the two files of one RFQ. */
export const MAX_IMPORT_FILES = 2;

/** Where the window is in its work: the files are on their way, then they are being read, and a reading that takes long is the AI reader's. */
type Phase = 'sending' | 'reading' | 'waiting';

/** What the person is told while the window works. */
const PROGRESS: Readonly<Record<Phase, string>> = {
  sending: 'Sending the files…',
  reading: 'Reading the files…',
  waiting: 'Reading the files with the AI reader…',
};

/** Said when the reading has taken longer than the window waits: the RFQ is only made while a window is waiting for the reading, so the files are imported again. */
export const READING_TOOK_TOO_LONG =
  'Reading the files is taking too long. Close this window and import the files again in a while: the RFQ is only made while this window is waiting for the reading.';

/**
 * Makes an RFQ from the customer's own files: their PDF, their Excel sheet, or both of the same RFQ. The customer is chosen, the files are sent ahead
 * (a file that was sent is not sent again if the reading is tried again), the reading is started, and while it takes it is asked about every two seconds
 * (a reading that takes a minute is the same as one that is done at once). When it is ready, or when no reader knows the layout (then the RFQ has the
 * files and no lines), the window closes with the reading, whose `rfqId` is the draft that was made, and the list opens it for checking.
 *
 * Where an AI reader is on, a file of a layout the system does not know is sent to an AI service, and the window says so before the person chooses (the
 * server says whether it is on). Such a reading takes a minute or more: it is asked about every two seconds, for five minutes at most, and the window says it
 * is being read with the AI reader. The RFQ is made when the person's own window asks for the reading, so a window that stops waiting makes none.
 *
 * A reading that failed leaves the window open with what the server said (its words are the server's: the AI reader refused, was not available, was given
 * too much, took too long, or gave an answer that could not be used), so that the person can choose other files.
 */
@Component({
  selector: 'erp-rfq-import-dialog',
  imports: [ReactiveFormsModule, Alert, FileUpload, FormGrid, FormModal, Select, Spinner],
  templateUrl: './rfq-import-dialog.html',
  styleUrl: './rfq-import-dialog.scss',
})
export class RfqImportDialog {
  private readonly api = inject(RfqsApi);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly accept = RFQ_FILE_ACCEPT;
  protected readonly maxFiles = MAX_IMPORT_FILES;
  protected readonly successMessage = 'RFQ made from the files. Check it before you submit it.';

  protected readonly form = new FormGroup({
    customerId: new FormControl<number | null>(null, { validators: [Validators.required] }),
    files: new FormControl<readonly File[] | null>(null, { validators: [Validators.required] }),
  });

  private readonly customers = toSignal(this.api.customers().pipe(catchError(() => of<readonly CustomerChoice[]>([]))), { initialValue: [] });
  protected readonly customerOptions = computed<readonly SelectOption<number>[]>(() => this.customers().map((customer) => ({ value: customer.id, label: `${customer.code} — ${customer.name}` })));

  /** Whether a file of a layout the system does not know is sent to an AI service. Not known, it is not said to be (nothing is shown). */
  protected readonly aiReading = toSignal(
    this.api.importOptions().pipe(
      map((options) => options.aiReading === true),
      catchError(() => of(false)),
    ),
    { initialValue: false },
  );
  protected readonly hint = computed(() =>
    this.aiReading()
      ? "Choose the customer's PDF, their Excel sheet, or both."
      : "Choose the customer's PDF, their Excel sheet, or both. The files are read here and nothing is sent anywhere else.",
  );

  /** What the window is doing, while it is doing it. */
  protected readonly phase = signal<Phase | null>(null);
  protected readonly progress = computed(() => (this.phase() === null ? null : PROGRESS[this.phase() as Phase]));

  /** The id the server gave each file that was sent: a reading that is tried again does not send them again. */
  private readonly sent = new WeakMap<File, number>();
  private destroyed = false;

  constructor() {
    this.destroyRef.onDestroy(() => (this.destroyed = true));
  }

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<RfqImportDetail>> => {
    const files = value.files ?? [];
    this.phase.set('sending');
    try {
      const ids = await this.send(files);
      if ('refused' in ids) {
        return ids.refused;
      }

      this.phase.set('reading');
      let reading = await firstValueFrom(this.api.startImport({ customerId: value.customerId as number, fileIds: ids.ids }));
      // A reading that takes long answers `reading` first (the AI reader's does), and is asked about until it says something else, for a while.
      const began = Date.now();
      while (reading.status === 'reading' && !this.destroyed) {
        this.phase.set('waiting');
        if (Date.now() - began >= READING_MAX_MS) {
          return { ok: false, message: READING_TOOK_TOO_LONG };
        }
        await new Promise<void>((resolve) => setTimeout(resolve, READING_POLL_MS));
        reading = await firstValueFrom(this.api.readingOf(reading.id));
      }

      if (reading.status === 'ready' || reading.status === 'unreadable') {
        return { ok: true, value: reading };
      }
      return { ok: false, message: reading.errorMessage ?? 'The files could not be read.' };
    } catch (error) {
      return refusal(ApiError.from(error));
    } finally {
      this.phase.set(null);
    }
  };

  /** The ids of the files, sending the ones that have not been sent. A file the server will not take is said beside the files. */
  private async send(files: readonly File[]): Promise<{ readonly ids: readonly number[] } | { readonly refused: FormSaveResult<RfqImportDetail> }> {
    const ids: number[] = [];
    for (const file of files) {
      let id = this.sent.get(file);
      if (id === undefined) {
        try {
          id = (await firstValueFrom(this.api.upload(file))).id;
        } catch (error) {
          return { refused: { ok: false, fieldErrors: { files: [`${file.name}: ${fileRefusal(error)}`] } } };
        }
        this.sent.set(file, id);
      }
      ids.push(id);
    }
    return { ids };
  }
}

/** What the server refused, as the window shows it: the files are called `files` here, and `fileIds` there. */
function refusal(failure: ApiError): FormSaveResult<RfqImportDetail> {
  const entries = Object.entries(failure.fieldErrors);
  if (entries.length === 0) {
    return { ok: false, message: failure.message };
  }
  return { ok: false, fieldErrors: Object.fromEntries(entries.map(([name, messages]) => [/^fileIds/i.test(name) ? 'files' : name, messages])) };
}
