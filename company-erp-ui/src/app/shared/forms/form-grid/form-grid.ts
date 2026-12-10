import { Component, Directive, computed, input } from '@angular/core';

export type FormGridColumns = 'auto' | 1 | 2;

/** `columns="2"` is the string "2" and `[columns]="2"` the number: both mean two. */
const toColumns = (value: FormGridColumns | '1' | '2'): FormGridColumns => (value === 'auto' ? 'auto' : Number(value) === 2 ? 2 : 1);

/**
 * Lays the fields of a form out in a grid that follows its OWN width, not the window's (a container query on the grid itself): one
 * column below 32rem, two from there, and three from 48rem inside a modal. So the same fields are one column on a phone, two in a
 * medium modal or on a page, and three in a wide modal, with no breakpoint for the screen to know about.
 *
 * `columns` can pin it: `1` is always one column, `2` always two. A field spans the whole row with `erpFormSpan="full"`.
 *
 * ```html
 * <erp-form-grid>
 *   <erp-text-input label="Company name" formControlName="name" />
 *   <erp-text-input label="Code" formControlName="code" />
 *   <erp-textarea label="Address" erpFormSpan="full" formControlName="address" />
 * </erp-form-grid>
 * ```
 *
 * It must be in a block context, not a flex or grid item that sizes to its content (it is size-contained, as a container must be).
 * A field with no label above it keeps the room a label would take, so that it lines up with the ones beside it.
 */
@Component({
  selector: 'erp-form-grid',
  template: '<div class="grid" [attr.data-columns]="columns()"><ng-content /></div>',
  styleUrl: './form-grid.scss',
})
export class FormGrid {
  readonly columns = input<FormGridColumns, FormGridColumns | '1' | '2'>('auto', { transform: toColumns });
}

/**
 * Makes a child of a form grid take the whole row: `erpFormSpan="full"`. `erpFormSpan="2"` does the same, also where the grid
 * has three columns.
 */
@Directive({
  selector: '[erpFormSpan]',
  host: { '[style.grid-column]': 'column()' },
})
export class FormSpan {
  readonly span = input<'full' | 2 | '2'>('full', { alias: 'erpFormSpan' });

  protected readonly column = computed(() => (this.span() === 'full' || Number(this.span()) === 2 ? '1 / -1' : null));
}
