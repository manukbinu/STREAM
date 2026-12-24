import {
  Component,
  DestroyRef,
  ElementRef,
  ErrorHandler,
  Injector,
  SimpleChange,
  afterNextRender,
  booleanAttribute,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  viewChild,
  type DoCheck,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl, ControlContainer, FormArray, FormGroup, FormGroupDirective, FormResetEvent, PristineChangeEvent, ValueChangeEvent } from '@angular/forms';
import { Subscription } from 'rxjs';
import { CancelButton, EditButton, SaveAndNewButton, SaveButton } from '../../actions/action-buttons';
import { FormActions } from '../../actions/form-actions';
import { Alert } from '../../components/alert/alert';
import { Button } from '../../components/button/button';
import { injectModal } from '../../modal/inject-modal';
import { ModalFooter } from '../../modal/modal-directives';
import { firstField, focusTargetWithin } from '../../modal/modal-focus';
import { NotificationService } from '../../overlays/toast/notification-service';
import { UI_TEXT } from '../../ui-text';
import { focusFirstInvalid } from '../control/focus-first-invalid';
import { applyServerErrors } from '../validation/server-errors';
import { VALIDATION_MESSAGES, describeErrors } from '../validation/validation-messages';
import type { FormSaveHandler, FormSaveResult } from './form-save-result';

/** The kinds of `<input>` that are a single line, where Enter saves. */
const SINGLE_LINE = new Set(['text', 'email', 'password', 'search', 'tel', 'url', 'number', 'date']);

/** What is wrong with the form as a whole (a check across fields, such as two passwords that must match): no field shows it. */
function groupErrors(control: AbstractControl): AbstractControl['errors'][] {
  const children = control instanceof FormGroup ? Object.values(control.controls) : control instanceof FormArray ? control.controls : [];
  return [...(children.length > 0 ? [control.errors] : []), ...children.flatMap(groupErrors)].filter((errors) => errors !== null);
}

/**
 * The piece every record form uses (docs/adr/0015). A feature writes a small component, opens it with `ModalService`, and puts this
 * around its fields; the modal's dirty and busy state, the footer, Save, validation, the server's answer and the toast are done here.
 *
 * ```html
 * <erp-form-modal [form]="form" [save]="save" successMessage="Company saved" (saved)="onSaved($event)">
 *   <erp-form-section heading="Identity">
 *     <erp-text-input label="Name" formControlName="name" />
 *   </erp-form-section>
 * </erp-form-modal>
 * ```
 *
 * - **Dirty and busy.** The modal is told when the form is dirty (so closing asks first) and is busy while `save` runs (closing is
 *   refused, and a second Save does nothing).
 * - **Save** (the button, or Enter in a single-line field, or Ctrl/Cmd+Enter anywhere; Enter in a text area is a new line): every
 *   field is touched; if the form is invalid the first invalid field gets the focus and nothing is sent. Otherwise `save` is called
 *   with `form.getRawValue()`.
 * - **When it worked:** the toast `successMessage` (if given), `(saved)`, and the modal closes with the saved value, which is what
 *   the opener's `closed` gives it. With *Save and New* (create mode, when the modal was opened with `saveAndNew`) it stays open:
 *   the form is reset (except `keepOnSaveAndNew`, control names whose values survive), the modal is not dirty, and the first field
 *   has the focus.
 * - **When it did not:** the server's field errors go beside their fields (`applyServerErrors`), anything else in a danger alert
 *   above the form, and focus goes to the first invalid field. The modal stays open and is not busy.
 * - **In a view** (`mode: 'view'`) the fields are read-only, the footer has Close and, with `canEdit`, Edit (`(editRequested)`: the
 *   feature opens the same record for editing). Nothing in it navigates.
 * - **When there is nothing left to save** (`closeOnly`): a record that was opened for editing and cannot be changed any more, because it was
 *   completed while it is open, has Close in the place of Cancel and Save, as a view has. The feature shows its fields read-only. If the button
 *   that was pressed goes with it, the focus is put on Close, and in the first field when there is something to save again.
 * - **The record's own actions.** Buttons the feature writes inside it with the attribute `erpFormModalActions` go to the start of the
 *   footer, in view and in edit, apart from Cancel, Save and Close (`<erp-open-button erpFormModalActions>Open year</erp-open-button>`). A
 *   block (`@if`, `@for`) whose one root element has the attribute is projected as well.
 *
 * `formControlName` works inside it, because it provides the form directive for the fields it contains.
 */
@Component({
  selector: 'erp-form-modal',
  imports: [Alert, Button, CancelButton, EditButton, FormActions, ModalFooter, SaveAndNewButton, SaveButton],
  // The fields are the feature's own content, so they cannot find a `<form [formGroup]>` in this component's template: the directive
  // is provided here, to the content, and driven by this component (see `ngDoCheck`).
  providers: [{ provide: ControlContainer, useFactory: () => new FormGroupDirective([], []) }],
  templateUrl: './form-modal.html',
  styleUrl: './form-modal.scss',
})
export class FormModal implements DoCheck {
  private readonly destroyRef = inject(DestroyRef);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly notifications = inject(NotificationService);
  private readonly errorHandler = inject(ErrorHandler);
  private readonly messages = inject(VALIDATION_MESSAGES);
  private readonly injector = inject(Injector);
  protected readonly text = inject(UI_TEXT);
  protected readonly container = inject(ControlContainer, { self: true }) as FormGroupDirective;
  protected readonly modal = injectModal<unknown, unknown>();

  readonly form = input.required<FormGroup>();
  /** Saves the record. Called with the form's raw value; tells what came of it as a `FormSaveResult`. Needed to create or edit. */
  readonly save = input<FormSaveHandler | undefined>(undefined);
  /** The words of the toast when it worked. No toast without it. */
  readonly successMessage = input<string | undefined>(undefined);
  /** What the primary button says when Save is not what it does ("Read files"). The preset's "Save" without it. */
  readonly saveLabel = input<string | undefined>(undefined);
  /** Names of the controls whose values stay when Save and New starts the form over. */
  readonly keepOnSaveAndNew = input<readonly string[]>([]);
  /** In a view: offers Edit. */
  readonly canEdit = input(false, { transform: booleanAttribute });
  /** Nothing in it can be changed (any more), although it was opened for editing: the footer has Close, and there is no Save. */
  readonly closeOnly = input(false, { transform: booleanAttribute });

  /** The record was saved: what `save` returned as its value, or the form's value. */
  readonly saved = output<unknown>();
  /** Edit was pressed in a view. */
  readonly editRequested = output<void>();

  protected readonly viewing = this.modal.mode === 'view';
  /** There is nothing to save. */
  protected readonly reading = computed(() => this.viewing || this.closeOnly());
  protected readonly offersSaveAndNew = this.modal.mode === 'create' && this.modal.config.saveAndNew === true;
  protected readonly busy = this.modal.busy;
  /** What the server said that no field could take. */
  protected readonly failures = signal<readonly string[]>([]);

  private readonly formElement = viewChild.required<ElementRef<HTMLFormElement>>('formElement');
  private readonly closeButton = viewChild('close', { read: ElementRef<HTMLElement> });
  private watched: FormGroup | null = null;
  private watching: Subscription | null = null;
  private andNew = false;
  private destroyed = false;

  constructor() {
    this.container.ngSubmit.pipe(takeUntilDestroyed()).subscribe(() => void this.handleSubmit());

    let wasReading: boolean | null = null;
    effect(() => {
      const reading = this.reading();
      if (wasReading !== null && wasReading !== reading) {
        afterNextRender(() => this.keepFocus(), { injector: this.injector });
      }
      wasReading = reading;
    });

    this.destroyRef.onDestroy(() => {
      this.destroyed = true;
      this.watching?.unsubscribe();
      this.container.ngOnDestroy();
    });
  }

  /**
   * Hands the form to the directive the fields find, before they look for it. A component's hooks run before those of what it
   * contains, and a signal input is already set by then: so this is the moment that cannot be late.
   */
  ngDoCheck(): void {
    const form = this.form();
    if (form === this.watched) {
      return;
    }

    const previous = this.container.form ?? null;
    this.container.form = form;
    this.container.ngOnChanges({ form: new SimpleChange(previous, form, previous === null) });

    this.watching?.unsubscribe();
    this.watched = form;
    this.modal.setDirty(form.dirty);
    this.watching = form.events.subscribe((event) => {
      if (event instanceof PristineChangeEvent || event instanceof ValueChangeEvent || event instanceof FormResetEvent) {
        this.modal.setDirty(form.dirty);
      }
    });
  }

  /** What the Save button does; so does Enter in a single-line field. The directive and the browser take it from here. */
  protected submit(andNew = false): void {
    if (this.busy() || this.reading()) {
      return;
    }

    this.andNew = andNew;
    const form = this.formElement().nativeElement;
    if (typeof form.requestSubmit === 'function') {
      form.requestSubmit();
    } else {
      // A browser from before `requestSubmit`: the same event, which the form directive listens for.
      form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    }
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.key !== 'Enter' || event.defaultPrevented || event.isComposing || this.reading()) {
      return;
    }

    const target = event.target;
    const singleLine = target instanceof HTMLInputElement && SINGLE_LINE.has(target.type);
    const multiLine = target instanceof HTMLTextAreaElement;
    // Enter in a text area is a new line; with Ctrl or Cmd it saves, from there and from anywhere else too.
    if ((singleLine && !multiLine) || ((event.ctrlKey || event.metaKey) && (singleLine || multiLine))) {
      event.preventDefault();
      this.submit(false);
    }
  }

  /** The buttons at the foot have changed, and the one that was pressed may be gone: whoever works with the keyboard would then be outside the modal, on the page behind it. */
  private keepFocus(): void {
    const { activeElement, body } = this.host.nativeElement.ownerDocument;
    if (activeElement !== null && activeElement !== body) {
      return;
    }
    const close = this.closeButton()?.nativeElement;
    (close === undefined ? firstField(this.host.nativeElement) : focusTargetWithin(close))?.focus();
  }

  private async handleSubmit(): Promise<void> {
    const form = this.form();
    const save = this.save();
    if (this.busy() || this.reading()) {
      return;
    }

    // What the server said last time is its answer to what was sent then; it is asked again.
    this.failures.set([]);
    applyServerErrors(form, {});
    form.markAllAsTouched();
    if (form.invalid) {
      if (!focusFirstInvalid(this.host.nativeElement)) {
        // Nothing in a field is wrong, so the fault is in how they go together: say so, or nothing would seem to happen.
        const words = groupErrors(form).flatMap((errors) => describeErrors(errors, this.messages, { label: undefined }));
        this.failures.set([...new Set(words)]);
      }
      return;
    }

    if (save === undefined) {
      throw new Error('erp-form-modal needs a `save` function to create or edit a record.');
    }

    const andNew = this.andNew && this.offersSaveAndNew;
    const value = form.getRawValue();
    this.modal.setBusy(true);
    let result: FormSaveResult;
    try {
      result = await (save as (value: unknown) => Promise<FormSaveResult>)(value);
    } catch (error) {
      // A save is meant to answer with a result. If it threw, it is a fault in the feature: report it, and tell the person it failed.
      this.errorHandler.handleError(error);
      result = { ok: false };
    } finally {
      this.modal.setBusy(false);
    }

    if (this.destroyed) {
      return;
    }
    if (result.ok) {
      this.succeeded(result.value ?? value, andNew);
    } else {
      this.failed(result);
    }
  }

  private succeeded(saved: unknown, andNew: boolean): void {
    const message = this.successMessage();
    if (message !== undefined) {
      this.notifications.success(message);
    }
    this.saved.emit(saved);

    if (!andNew) {
      this.modal.close(saved);
      return;
    }

    // Save and New: the record is saved and the form starts over for the next one, keeping what was asked to be kept.
    const form = this.form();
    const kept = this.keepOnSaveAndNew().map((name) => [name, form.get(name)?.getRawValue()] as const);
    this.modal.notifySaved(saved);
    this.container.resetForm();
    for (const [name, value] of kept) {
      form.get(name)?.setValue(value);
    }
    this.modal.setDirty(false);
    // As when the modal opened: the first field.
    firstField(this.host.nativeElement)?.focus();
  }

  private failed(result: Extract<FormSaveResult, { ok: false }>): void {
    const placed = Object.keys(result.fieldErrors ?? {}).length > 0;
    const unplaced = applyServerErrors(this.form(), result.fieldErrors);
    const messages = [...(result.message ? [result.message] : []), ...unplaced];
    this.failures.set(messages.length > 0 || placed ? messages : [this.text.saveFailed]);

    if (!focusFirstInvalid(this.host.nativeElement)) {
      // Nothing to put right in a field: the person needs to see what the alert says.
      this.host.nativeElement.querySelector('erp-alert')?.scrollIntoView?.({ block: 'nearest' });
    }
  }
}
