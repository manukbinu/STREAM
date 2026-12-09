import { Component, TemplateRef, booleanAttribute, computed, inject, input, viewChild } from '@angular/core';
import { UI_TEXT } from '../../ui-text';

/**
 * One term and its value, in an `erp-description-list`: `<erp-description-item label="Email" [value]="company.email" />`.
 *
 * The value is the `value` input (text or a number) or whatever is written inside the tag: a status badge, a link, a few words in
 * several elements. With neither, the item says it is not set: a dash for the eye and "Not set" for a screen reader, the same as a
 * read-only field of a form. Write what is inside the tag against the tags (`>{{ value }}<`, not `> {{ value }} <`), or the spaces count as a
 * value and the item is not empty.
 *
 * This component draws nothing where it is written. The list lays the items out, so that its `<dl>` is made of `<dt>` and `<dd>` as the
 * HTML requires, and puts each item's content in its `<dd>`.
 */
@Component({
  selector: 'erp-description-item',
  template: `
    <ng-template #content>
      <span class="value" [attr.data-multiline]="multiline() ? '' : null"
        ><span class="text">{{ shown() }}</span
        ><span class="content"><ng-content /></span
        ><span class="none"><span aria-hidden="true">&mdash;</span><span class="hidden">{{ text.noValue }}</span></span></span
      >
    </ng-template>
  `,
  styleUrl: './description-item.scss',
  host: { hidden: '' },
})
export class DescriptionItem {
  protected readonly text = inject(UI_TEXT);

  /** What the value is: its name. */
  readonly label = input.required<string>();
  /** The value, when it is text or a number. Anything written inside the tag is shown as well. */
  readonly value = input<string | number | null | undefined>(undefined);
  /** Keeps the line breaks of the value, for a note or a description of several lines. */
  readonly multiline = input(false, { transform: booleanAttribute });

  /** What the list puts in the `<dd>`. */
  readonly template = viewChild.required<TemplateRef<unknown>>('content');

  protected readonly shown = computed(() => {
    const value = this.value();
    return value === null || value === undefined ? '' : String(value).trim();
  });
}
