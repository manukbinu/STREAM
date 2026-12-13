import {
  DestroyRef,
  Directive,
  ElementRef,
  afterNextRender,
  booleanAttribute,
  computed,
  inject,
  input,
  isDevMode,
  model,
  signal,
  type AfterContentChecked,
  type OnInit,
} from '@angular/core';
import {
  ControlContainer,
  FormResetEvent,
  FormSubmittedEvent,
  NgControl,
  Validators,
  type AbstractControl,
  type ControlValueAccessor,
  type ValidationErrors,
} from '@angular/forms';
import { Subscription } from 'rxjs';
import { ModalRef } from '../../modal/modal-ref';
import { ModalSizing } from '../../modal/modal-sizing';
import { UI_TEXT } from '../../ui-text';
import { VALIDATION_MESSAGES, describeErrors } from '../validation/validation-messages';
import { LIVE_CONTROLS } from './live-controls';
import { registerControl } from './control-registry';

/** The height of a control, from the `--erp-control-height-*` tokens: the same three sizes as a button. */
export type ControlSize = 'sm' | 'md' | 'lg';

let nextId = 0;

/**
 * What every form control of the library is built on, so that all of them behave the same in a zoneless OnPush application.
 *
 * **It is a `ControlValueAccessor`, without providing `NG_VALUE_ACCESSOR`.** It injects `NgControl` (`self`, optional) and sets
 * itself as its value accessor, so a control works with `formControlName` and `[formControl]`, and with no form at all (then the
 * value is its `value` model: `[(value)]`). Nothing else has to be provided.
 *
 * **State is signals.** `value`, `isDisabled`, `touched`, `dirty`, `invalid`, `pending`, `errors`, `isRequired` and `isReadonly` are all
 * signals, because a zoneless application does not refresh a view when a `FormControl` becomes touched or invalid; the base listens
 * to the control's `events` (value, status, pristine, touched, submitted, reset) and to the form's own submit and reset, and the
 * template reads signals. That is also why a field shows its messages the moment the form is submitted, even if nobody called
 * `markAllAsTouched()`, and hides them again when it is reset. `showErrors` is "invalid, and touched or submitted"; `errorMessages`
 * are the words for the current errors from the `VALIDATION_MESSAGES` registry, using the control's label.
 *
 * **Required** is true for the `required` input, for `Validators.required` and for `Validators.requiredTrue` in the control's
 * validators (pass them as an array: a composed validator hides them).
 *
 * **Ids and accessibility.** `id` is the native element's id; `hintId` and `messageId` are those of the hint and of the live region
 * for messages, and `describedBy` is the ready `aria-describedby` for whichever of them is on screen. A control puts `aria-invalid`,
 * `aria-required` and `aria-describedby` on its native element the same way. A control needs a `label` or an `ariaLabel`; one with
 * neither is reported in the console in development.
 *
 * **In a view** (a modal opened with `mode: 'view'`) every control is read-only, exactly as if `readonly` were set: a flat value,
 * no well, no placeholder, no required mark, no message line. A feature never disables a form to show a record.
 *
 * **In a modal** a control registers its `weight` (1, or 2 for a tall control) with `ModalSizing` while it exists, which is how the
 * modal picks its size (docs/adr/0015).
 *
 * **Focus.** `focus()` focuses the element the template marked `data-erp-focus`; the form modal uses it to land on the first
 * invalid field (`focusFirstInvalid`).
 *
 * A subclass is a component whose template puts `erp-form-field` around its native element. It calls `commit()` when the person
 * changes the value and `touch()` when they leave. It must not override `ngOnInit`, `ngAfterContentChecked` or `writeValue`
 * without calling `super`.
 */
// `data-erp-control` is CONTROL_ATTRIBUTE (control-registry.ts), which is how `focusFirstInvalid` finds the controls in a region.
@Directive({ host: { 'data-erp-control': '' } })
export abstract class ErpControl<T> implements ControlValueAccessor, OnInit, AfterContentChecked {
  protected readonly ngControl = inject(NgControl, { self: true, optional: true });
  private readonly container = inject(ControlContainer, { optional: true, host: true, skipSelf: true });
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly text = inject(UI_TEXT);
  private readonly registry = inject(VALIDATION_MESSAGES);
  private readonly modal = inject(ModalRef, { optional: true });
  private readonly sizing = inject(ModalSizing, { optional: true });
  private readonly destroyRef = inject(DestroyRef);

  // --- what a screen says -------------------------------------------------------------------------------------------------

  /** The visible label. */
  readonly label = input<string | undefined>(undefined);
  /** Shown under the control until there is something to say about its value. */
  readonly hint = input<string | undefined>(undefined);
  /** The accessible name of a control that sits where a label elsewhere names it. Needed when there is no `label`. */
  readonly ariaLabel = input<string | undefined>(undefined);
  readonly size = input<ControlSize>('md');
  /** Shows the value and nothing to change it with. A control in a modal that shows a record is read-only whatever this says. */
  readonly readonly = input(false, { transform: booleanAttribute });
  /** Marks the field as required, for a requirement the form's validators do not say (they do: see `isRequired`). */
  readonly required = input(false, { transform: booleanAttribute });
  /** With a form, disable the form's control instead: `control.disable()`. */
  readonly disabled = input(false, { transform: booleanAttribute });

  /**
   * What the control holds. With a form this mirrors the form's value; without one it is the value (`[(value)]`), and
   * `(valueChange)` says when the person changes it.
   */
  readonly value = model<T | null>(null);

  // --- state, as signals ----------------------------------------------------------------------------------------------------

  /** Bumped when the control reports a change; the state below reads it, which is what makes it refresh a zoneless view. */
  private readonly revision = signal(0);
  private readonly formDisabled = signal(false);
  private readonly formSubmitted = signal(false);
  private readonly watchedControl = signal<AbstractControl | null>(null);
  /** In a modal that shows a record, unless a part of it says it is a place to work (`provideLiveControls`). */
  private readonly viewMode = this.modal?.mode === 'view' && !inject(LIVE_CONTROLS);

  private fromControl<R>(read: (control: AbstractControl) => R, none: R) {
    return computed(() => {
      this.revision();
      const control = this.watchedControl();
      return control === null ? none : read(control);
    });
  }

  /** Disabled by the form (`setDisabledState`) or by the `disabled` input. */
  readonly isDisabled = computed(() => this.disabled() || this.formDisabled());
  /** Read-only by the `readonly` input, or because the control is in a modal that shows a record. */
  readonly isReadonly = computed(() => this.readonly() || this.viewMode);
  readonly touched = this.fromControl((control) => control.touched, false);
  readonly dirty = this.fromControl((control) => control.dirty, false);
  readonly invalid = this.fromControl((control) => control.invalid, false);
  readonly pending = this.fromControl((control) => control.pending, false);
  readonly errors = this.fromControl((control) => control.errors, null);
  /** The form has been submitted (and not reset since), so its fields say what is wrong even if nobody touched them. */
  readonly submitted = this.formSubmitted.asReadonly();
  /** Required by the `required` input, or because the form's validators say so (`Validators.required`, `Validators.requiredTrue`). */
  readonly isRequired = computed(() => {
    this.revision();
    const control = this.watchedControl();
    return (
      this.required() ||
      (control !== null && (control.hasValidator(Validators.required) || control.hasValidator(Validators.requiredTrue)))
    );
  });

  /** Whether to say what is wrong: it is wrong, and the person has been there or has asked to save. */
  readonly showErrors = computed(() => this.invalid() && (this.touched() || this.submitted()) && !this.isReadonly());
  /** The words for the current errors, one per error key, when they are to be shown. */
  readonly errorMessages = computed(() =>
    this.showErrors() ? describeErrors(this.visibleErrors(this.errors()), this.registry, { label: this.label() ?? this.ariaLabel() }) : [],
  );

  // --- ids ------------------------------------------------------------------------------------------------------------------

  /** The id of the native element, which the label points at. */
  readonly id = `erp-control-${nextId++}`;
  readonly labelId = `${this.id}-label`;
  readonly hintId = `${this.id}-hint`;
  /** The id of the live region that holds the messages. */
  readonly messageId = `${this.id}-messages`;

  /**
   * `aria-describedby`: the hint while there is no message, and the messages while there are. `null` when there is neither, and while
   * the control is read-only, which has no line for either.
   */
  protected readonly describedBy = computed(() =>
    this.isReadonly() ? null : this.errorMessages().length > 0 ? this.messageId : this.hint() ? this.hintId : null,
  );

  /** What it weighs when a modal works out its size: 1 for a line, 2 for a tall control. */
  protected readonly modalWeight: number = 1;

  /**
   * The errors to put into words. A control that knows one error explains another (a date that is half typed is not "required") drops the
   * one that would only say the same thing twice. The default says them all.
   */
  protected visibleErrors(errors: ValidationErrors | null): ValidationErrors | null {
    return errors;
  }

  private onChange: (value: T | null) => void = () => undefined;
  private onTouched: () => void = () => undefined;
  private watched: AbstractControl | null = null;
  private subscription: Subscription | null = null;

  constructor() {
    if (this.ngControl !== null) {
      // The Angular Material pattern: providing NG_VALUE_ACCESSOR with forwardRef would make NgControl impossible to inject here.
      this.ngControl.valueAccessor = this;
    }

    const unregister = registerControl(this.host.nativeElement, this);
    this.destroyRef.onDestroy(() => {
      unregister();
      this.subscription?.unsubscribe();
    });

    afterNextRender(() => {
      if (isDevMode() && !this.isNamed()) {
        console.warn(`<${this.host.nativeElement.localName}> has no label and no ariaLabel, so nothing names it for a screen reader.`);
      }
    });
  }

  ngOnInit(): void {
    if (this.sizing !== null) {
      this.destroyRef.onDestroy(this.sizing.register(this.modalWeight));
    }
  }

  /**
   * Runs for every check of the view the control is in, which is the first moment the form directive (a later directive on the same
   * element) has wired the control: the form's control is not known to this directive's constructor or to `ngOnInit`.
   */
  ngAfterContentChecked(): void {
    this.watch();
  }

  // --- ControlValueAccessor -------------------------------------------------------------------------------------------------

  writeValue(value: T | null): void {
    this.value.set(value);
    // The form can change more than the value with this call (reset(), with or without events): read its state again.
    this.revision.update((count) => count + 1);
  }

  registerOnChange(onChange: (value: T | null) => void): void {
    this.onChange = onChange;
    this.watch();
  }

  registerOnTouched(onTouched: () => void): void {
    this.onTouched = onTouched;
  }

  setDisabledState(isDisabled: boolean): void {
    this.formDisabled.set(isDisabled);
  }

  // --- for the control itself -----------------------------------------------------------------------------------------------

  /** The person changed the value: keep it and tell the form. */
  protected commit(next: T | null): void {
    this.value.set(next);
    this.onChange(next);
  }

  /** The person has left the control. */
  protected touch(): void {
    this.onTouched();
  }

  /** Whether something names the control: a label, an accessible name, or (for a checkbox) the words put inside it. */
  protected isNamed(): boolean {
    return !!this.label() || !!this.ariaLabel();
  }

  /** The element `focus()` focuses: the one the template marked `data-erp-focus`. */
  protected focusTarget(): HTMLElement | null {
    return this.host.nativeElement.querySelector<HTMLElement>('[data-erp-focus]');
  }

  /** Moves keyboard focus to the control's primary native element. */
  focus(options?: FocusOptions): void {
    this.focusTarget()?.focus(options);
  }

  // --- watching the form ----------------------------------------------------------------------------------------------------

  /** Follows the form's control for as long as it is the same one, and starts again if the form is given another. */
  private watch(): void {
    const control = this.ngControl?.control ?? null;
    if (control === this.watched) {
      return;
    }

    this.subscription?.unsubscribe();
    this.watched = control;
    this.watchedControl.set(control);
    if (control === null) {
      this.subscription = null;
      return;
    }

    const subscription = new Subscription();
    subscription.add(
      control.events.subscribe((event) => {
        if (event instanceof FormResetEvent) {
          this.formSubmitted.set(false);
        }
        this.revision.update((count) => count + 1);
      }),
    );

    // A submit is announced on the form the page's `<form>` is bound to, not on its controls.
    const directive = this.container?.formDirective as unknown as { control?: AbstractControl; submitted?: boolean } | null | undefined;
    const form = directive?.control ?? control.root;
    if (form !== control) {
      subscription.add(
        form.events.subscribe((event) => {
          if (event instanceof FormSubmittedEvent) {
            this.formSubmitted.set(true);
          } else if (event instanceof FormResetEvent) {
            this.formSubmitted.set(false);
          }
        }),
      );
    }

    // A field that appears after the form was submitted still says what is wrong with it.
    this.formSubmitted.set(directive?.submitted === true);
    this.subscription = subscription;
    this.revision.update((count) => count + 1);
  }
}
