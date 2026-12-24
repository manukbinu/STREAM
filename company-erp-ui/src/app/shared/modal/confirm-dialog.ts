import { Component, inject } from '@angular/core';
import { Button } from '../components/button/button';
import { FormActions } from '../actions/form-actions';
import { UI_TEXT } from '../ui-text';
import { ModalAutofocus, ModalFooter } from './modal-directives';
import { ModalRef } from './modal-ref';
import type { ConfirmOptions } from './modal-types';

/**
 * The content of a yes or no question (ConfirmService opens it in a small modal). The answer that goes ahead closes the modal
 * with `true`, the other with `false`; Escape and a click on the dimmed page are "no".
 *
 * The emphasised answer is the filled button, sits last and has focus when the question appears. For a question about something
 * destructive that is the safe answer, so that pressing Enter by reflex does no harm.
 */
@Component({
  selector: 'erp-confirm-dialog',
  imports: [Button, FormActions, ModalFooter, ModalAutofocus],
  template: `
    <div [id]="modal.descriptionId">
      <p class="message">{{ options.message }}</p>
      @if (points.length > 0) {
        <ul class="points">
          @for (point of points; track $index) {
            <li>{{ point }}</li>
          }
        </ul>
      }
    </div>

    <ng-template erpModalFooter>
      <erp-form-actions class="actions">
        @if (emphasis === 'confirm') {
          <erp-button (action)="modal.close(false)">{{ cancelLabel }}</erp-button>
          <erp-button [variant]="options.tone === 'danger' ? 'danger' : 'primary'" erpModalAutofocus (action)="modal.close(true)">
            {{ confirmLabel }}
          </erp-button>
        } @else {
          <erp-button (action)="modal.close(true)">{{ confirmLabel }}</erp-button>
          <erp-button variant="primary" erpModalAutofocus (action)="modal.close(false)">{{ cancelLabel }}</erp-button>
        }
      </erp-form-actions>
    </ng-template>
  `,
  styles: `
    :host {
      display: block;
    }

    .message {
      margin: 0;
      line-height: var(--erp-line-height-relaxed);
    }

    .points {
      margin: var(--erp-space-3) 0 0;
      padding-inline-start: var(--erp-space-5);
      line-height: var(--erp-line-height-relaxed);
    }

    .actions {
      flex: 1;
    }
  `,
})
export class ConfirmDialog {
  private readonly text = inject(UI_TEXT);
  protected readonly modal = inject(ModalRef) as ModalRef<boolean, ConfirmOptions>;
  protected readonly options = this.modal.data;
  protected readonly points = this.options.points ?? [];

  protected readonly confirmLabel = this.options.confirmLabel ?? this.text.confirm;
  protected readonly cancelLabel = this.options.cancelLabel ?? this.text.cancel;
  protected readonly emphasis = this.options.emphasis ?? (this.options.tone === 'danger' ? 'cancel' : 'confirm');
}
