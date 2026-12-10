import { Injector, Service, inject, runInInjectionContext, type Type } from '@angular/core';
import { firstValueFrom, lastValueFrom, type Observable } from 'rxjs';
import { injectModal } from '../modal/inject-modal';
import { ModalService } from '../modal/modal-service';
import type { ModalConfig, ModalHeader, ModalMode, ModalSize } from '../modal/modal-types';
import { ModalRef } from '../modal/modal-ref';
import { NotificationService } from '../overlays/toast/notification-service';
import { UI_TEXT } from '../ui-text';

/** What a record's form finds in its modal: the id and, in view and edit, the record as it was loaded. In create there is neither. */
export interface RecordModalData<TRecord> {
  readonly id: number | null;
  readonly record: TRecord | null;
}

/**
 * Everything the library needs to open one kind of record in the modal (docs/adr/0015): which component is the form, how to load a record,
 * and what the header says. A feature writes one of these per record and nothing else about opening it.
 *
 * ```ts
 * export const companyModal = defineRecordModal<CompanyDetail, CompanyDetail>({
 *   component: CompanyForm,
 *   load: (id) => inject(CompaniesApi).get(id),
 *   header: (mode, company) => ({ title: mode === 'create' ? 'Add company' : company?.name ?? 'Company', recordLabel: company?.code }),
 * });
 * ```
 */
export interface RecordModalDefinition<TRecord, TResult = TRecord> {
  /** The form. It reads `injectRecordModal()`, shows the fields with `erp-form-modal`, and closes the modal with the saved record. */
  readonly component: Type<unknown>;
  /** Reads a record for a view or an edit. It runs in an injection context, so it can `inject()` the feature's API service. */
  readonly load: (id: number) => Observable<TRecord>;
  /** The title and the rest of the header, for a mode and (unless it is create) the loaded record. */
  readonly header: (mode: ModalMode, record: TRecord | null) => ModalHeader;
  /** `auto` unless the form sizes badly; `fullscreen` for a record with lines. */
  readonly size?: ModalSize | 'auto';
  /** Create mode offers Save and New. */
  readonly saveAndNew?: boolean;
  /** Phantom: ties the result type to the definition. Never set. */
  readonly result?: TResult;
}

/** Declares a record's modal. It returns the definition as it is; the function exists so that the types are inferred in one place. */
export function defineRecordModal<TRecord, TResult = TRecord>(definition: RecordModalDefinition<TRecord, TResult>): RecordModalDefinition<TRecord, TResult> {
  return definition;
}

/** What a form says to close the view that it was opened in, and open the same record for editing instead. */
const EDIT_REQUESTED = Symbol('record-edit-requested');

/** What the form of a record modal sees (see `injectRecordModal`). */
export interface RecordModalContext<TRecord, TResult> {
  readonly modal: ModalRef<TResult, RecordModalData<TRecord>>;
  readonly mode: ModalMode;
  readonly id: number | null;
  /** The record being viewed or edited; null in create. */
  readonly record: TRecord | null;
  /** In a view: close it and open the same record for editing. Wire it to `erp-form-modal`'s `(editRequested)`. */
  requestEdit(): void;
}

/** The handle on the modal and the record it holds, for the form component. Call it like `inject()`, in a constructor or a field initialiser. */
export function injectRecordModal<TRecord = unknown, TResult = unknown>(): RecordModalContext<TRecord, TResult> {
  const modal = injectModal<RecordModalData<TRecord>, TResult>();
  return {
    modal,
    mode: modal.mode,
    id: modal.data.id,
    record: modal.data.record,
    requestEdit: () => modal.close(EDIT_REQUESTED as unknown as TResult),
  };
}

export type RecordModalRequest = { readonly mode: 'create' } | { readonly mode: 'view' | 'edit'; readonly id: number };

export interface RecordModalOptions {
  /** The injector the form is created from: the screen's, so the form sees what the screen provides. */
  readonly injector?: Injector;
  /** Called when the modal changes from a view to an edit, so the address can follow. */
  readonly onModeChange?: (mode: ModalMode, id: number | null) => void;
  /** Save and New saved a record and the modal stayed open. `result` says nothing of it, so a screen that shows the records listens here. */
  readonly onSavedAndNew?: (saved: unknown) => void;
}

/** An open record modal, as the screen that opened it sees it. */
export interface RecordModalHandle<TResult> {
  /** Resolves when the modal has closed: with what the form closed it with (the saved record), or nothing if it was dismissed or could not open. */
  readonly result: Promise<TResult | undefined>;
  /** Closes it the way the close button does: asks first if there are unsaved changes. Resolves to whether it closed. */
  requestClose(): Promise<boolean>;
  /** Closes it now without asking (the screen is going away). */
  close(): void;
}

/**
 * Opens a record in the modal: loads it first when it is a view or an edit (so the form has it at its first render and the modal can size
 * itself from the fields, ADR 0015), and says so in a toast when it cannot be opened. A view that asks for editing is closed and the same
 * record is opened for editing, in the same place.
 */
@Service()
export class RecordModals {
  private readonly modals = inject(ModalService);
  private readonly notifications = inject(NotificationService);
  private readonly rootInjector = inject(Injector);
  private readonly text = inject(UI_TEXT);

  open<TRecord, TResult>(
    definition: RecordModalDefinition<TRecord, TResult>,
    request: RecordModalRequest,
    options: RecordModalOptions = {},
  ): RecordModalHandle<TResult> {
    let current: ModalRef<TResult | typeof EDIT_REQUESTED, RecordModalData<TRecord>> | null = null;
    let cancelled = false;

    const run = async (): Promise<TResult | undefined> => {
      let mode: ModalMode = request.mode;
      const id = request.mode === 'create' ? null : request.id;

      for (;;) {
        let record: TRecord | null = null;
        if (id !== null) {
          const loaded = await this.load(definition, id, options.injector ?? this.rootInjector);
          if (loaded === null || cancelled) {
            return undefined;
          }
          record = loaded.record;
        }

        const config: ModalConfig<RecordModalData<TRecord>> = {
          ...definition.header(mode, record),
          mode,
          size: definition.size ?? 'auto',
          saveAndNew: mode === 'create' && definition.saveAndNew === true,
          data: { id, record },
          injector: options.injector,
        };
        const ref = this.modals.open<unknown, TResult | typeof EDIT_REQUESTED, RecordModalData<TRecord>>(definition.component, config);
        current = ref;
        ref.saved.subscribe((saved) => options.onSavedAndNew?.(saved));
        const result = await lastValueFrom(ref.closed, { defaultValue: undefined });
        current = null;

        if (result === EDIT_REQUESTED && !cancelled) {
          mode = 'edit';
          options.onModeChange?.(mode, id);
          continue;
        }
        return result === EDIT_REQUESTED ? undefined : result;
      }
    };

    return {
      result: run(),
      requestClose: () => (current === null ? Promise.resolve(true) : current.requestClose()),
      close: () => {
        cancelled = true;
        current?.close();
      },
    };
  }

  /** The record, or null after telling the person why it could not be had. */
  private async load<TRecord, TResult>(
    definition: RecordModalDefinition<TRecord, TResult>,
    id: number,
    injector: Injector,
  ): Promise<{ readonly record: TRecord } | null> {
    try {
      const record = await firstValueFrom(runInInjectionContext(injector, () => definition.load(id)));
      return { record };
    } catch (error) {
      const failure = error as { readonly status?: unknown; readonly message?: unknown };
      const message = failure.status === 404 ? this.text.recordNotFound : typeof failure.message === 'string' && failure.message.length > 0 ? failure.message : this.text.recordLoadFailed;
      this.notifications.error(message);
      return null;
    }
  }
}
