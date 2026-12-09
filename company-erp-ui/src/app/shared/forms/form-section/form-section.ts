import { Component, input } from '@angular/core';
import { FormGrid, type FormGridColumns } from '../form-grid/form-grid';

let nextId = 0;

/**
 * A titled part of a form: a small heading over a hairline, an optional sentence under it, and a form grid for the fields. A long form
 * is a few sections, so that it can be read and so that the person can tell where they are.
 *
 * ```html
 * <erp-form-section heading="Identity" description="How the company appears on documents.">
 *   <erp-text-input label="Name" formControlName="name" />
 *   <erp-text-input label="Code" formControlName="code" />
 * </erp-form-section>
 * ```
 *
 * The fields register their own weight with the modal, so a section adds none. The heading is a heading of `headingLevel` in the
 * page's outline (3 below a modal's title), and the section is a named group of fields.
 */
@Component({
  selector: 'erp-form-section',
  imports: [FormGrid],
  templateUrl: './form-section.html',
  styleUrl: './form-section.scss',
})
export class FormSection {
  protected readonly headingId = `erp-form-section-${nextId++}`;

  readonly heading = input.required<string>();
  readonly description = input<string | undefined>(undefined);
  readonly headingLevel = input<2 | 3 | 4 | 5 | 6>(3);
  /** Passed to the grid. */
  readonly columns = input<FormGridColumns, FormGridColumns | '1' | '2'>('auto', { transform: (value) => (value === 'auto' ? 'auto' : Number(value) === 2 ? 2 : 1) });
}
