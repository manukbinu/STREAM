import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule, type AbstractControl, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { FormActions } from '../actions/form-actions';
import { Button } from '../components/button/button';
import { Textarea } from '../forms/textarea/textarea';
import { UI_TEXT } from '../ui-text';
import { ModalAutofocus, ModalFooter } from './modal-directives';
import { ModalRef } from './modal-ref';
import type { ReasonOptions } from './modal-types';

/** A reason of nothing but spaces is no reason; one shorter than `minLength` says how long it has to be. */
const reasonRule =
  (minLength: number): ValidatorFn =>
  (control: AbstractControl): ValidationErrors | null => {
    const length = String(control.value ?? '').trim().length;
    return length === 0 ? { required: true } : length < minLength ? { minlength: { requiredLength: minLength, actualLength: length } } : null;
  };

/**
 * The content of a question answered in words (ConfirmService.askReason opens it in a small modal): a sentence about what is about to happen,
 * a box for the reason, and two answers. The one that goes ahead stays switched off until the reason is more than spaces (and as long as it was
 * asked to be); Escape and Cancel close it with no reason, and a click on the dimmed page does nothing, because a reason that has been typed is not
 * to be thrown away by a stray click.
 *
 * Focus starts in the box. Enter is a new line there, as in any text area; Ctrl or Cmd with Enter answers, once the reason is good enough.
 */
@Component({
  selector: 'erp-reason-dialog',
  imports: [ReactiveFormsModule, Button, FormActions, ModalAutofocus, ModalFooter, Textarea],
  template: `
    <p class="message" [id]="modal.descriptionId">{{ options.message }}</p>

    <erp-textarea
      erpModalAutofocus
      required
      [label]="options.label"
      [rows]="3"
      [maxlength]="options.maxLength ?? null"
      [counter]="options.maxLength !== undefined"
      [formControl]="reason"
      (keydown.control.enter)="confirm()"
      (keydown.meta.enter)="confirm()"
    />

    <ng-template erpModalFooter>
      <erp-form-actions class="actions">
        <erp-button (action)="modal.requestClose()">{{ cancelLabel }}</erp-button>
        <erp-button variant="primary" [disabled]="!valid()" (action)="confirm()">{{ confirmLabel }}</erp-button>
      </erp-form-actions>
    </ng-template>
  `,
  styles: `
    :host {
      display: block;
    }

    .message {
      margin: 0 0 var(--erp-space-4);
      line-height: var(--erp-line-height-relaxed);
    }

    .actions {
      flex: 1;
    }
  `,
})
export class ReasonDialog {
  private readonly text = inject(UI_TEXT);
  protected readonly modal = inject(ModalRef) as ModalRef<string, ReasonOptions>;
  protected readonly options = this.modal.data;

  protected readonly confirmLabel = this.options.confirmLabel ?? this.text.confirm;
  protected readonly cancelLabel = this.options.cancelLabel ?? this.text.cancel;

  protected readonly reason = new FormControl('', { nonNullable: true, validators: [reasonRule(Math.max(1, this.options.minLength ?? 1))] });
  private readonly status = toSignal(this.reason.statusChanges, { initialValue: this.reason.status });
  protected readonly valid = computed(() => this.status() === 'VALID');

  protected confirm(): void {
    if (this.valid()) {
      this.modal.close(this.reason.value.trim());
    }
  }
}
