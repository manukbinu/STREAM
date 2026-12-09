import { Component } from '@angular/core';

/**
 * The footer of a form: the action buttons, together, at the end of the line and wrapping on narrow screens.
 * Put the dismissing action first and the primary action last: `<erp-cancel-button /> <erp-save-button />`.
 */
@Component({
  selector: 'erp-form-actions',
  template: '<ng-content />',
  styles: `
    :host {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: flex-end;
      gap: var(--erp-form-actions-gap);
    }
  `,
})
export class FormActions {}
