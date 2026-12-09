import { Component, booleanAttribute, computed, inject, input } from '@angular/core';
import { UI_TEXT } from '../../ui-text';

/**
 * What a read-only field shows in place of its control: the value as flat text, which wraps (an input would cut it off), or a dash
 * when there is none, with "not set" for a screen reader. It is the library's own piece (not exported): the controls draw it when they
 * are read-only, and it can be focused by script (`focus()` of the control) but is not in the tab order.
 */
@Component({
  selector: 'erp-field-value',
  template: `
    <div class="value" data-erp-focus tabindex="-1" [attr.data-empty]="empty() ? '' : null" [attr.data-multiline]="multiline() ? '' : null">
      @if (empty()) {
        <span aria-hidden="true">&mdash;</span><span class="hidden">{{ text.noValue }}</span>
      } @else {
        <ng-container>{{ value() }}</ng-container>
      }
    </div>
  `,
  styleUrl: './field-value.scss',
})
export class FieldValue {
  protected readonly text = inject(UI_TEXT);

  readonly value = input<string | null | undefined>(undefined);
  /** Keeps the line breaks of the text, for a text area. */
  readonly multiline = input(false, { transform: booleanAttribute });

  protected readonly empty = computed(() => (this.value() ?? '') === '');
}
