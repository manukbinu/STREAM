import { Component, Directive, TemplateRef, booleanAttribute, contentChild, inject, input } from '@angular/core';

export type ColumnAlign = 'start' | 'center' | 'end';

/** The widths of a table at which a column gives way, measured on the table's own width (a container query), not on the window's. */
export type ColumnBreakpoint = 'sm' | 'md' | 'lg' | 'xl';

/** `fit` is as narrow as what it holds, on one line: a status, a date, the actions. `auto` shares what is left. */
export type ColumnWidth = 'auto' | 'fit';

/** What the template of a cell is given: `let-row` is the row; `let-index="index"` is its place on the page, from 0. */
export interface CellContext<T = unknown> {
  readonly $implicit: T;
  readonly row: T;
  readonly index: number;
}

/**
 * The template of a column's cells: `<ng-template erpCell let-row>{{ row.name }}</ng-template>`, written inside an `erp-column`. It is
 * drawn once for each row, with the row as `let-row`. The row is not typed in the template (it is `any` there): the screen knows what it
 * is giving the table.
 */
@Directive({ selector: 'ng-template[erpCell]' })
export class DataCell {
  readonly template = inject<TemplateRef<CellContext>>(TemplateRef);
}

/** What the template of a cell under the table is given: `let-row` is the row of `footerRows`; `let-index="index"` is its place, from 0. */
export type FooterCellContext = CellContext;

/**
 * The template of a column's cells in the rows that stand under the table and sum it up (`footerRows`): `<ng-template erpFooterCell
 * let-row>{{ row.total }}</ng-template>`, written inside an `erp-column` beside its `erpCell`. A column without one has empty cells there.
 */
@Directive({ selector: 'ng-template[erpFooterCell]' })
export class DataFooterCell {
  readonly template = inject<TemplateRef<FooterCellContext>>(TemplateRef);
}

/**
 * A column of an `erp-data-table`, written inside it. It draws nothing where it is written: the table reads it, and draws the header and
 * the cells itself.
 *
 * ```html
 * <erp-column id="code" header="Code" sortable primary><ng-template erpCell let-row>{{ row.code }}</ng-template></erp-column>
 * <erp-column id="branches" header="Branches" align="end" hideBelow="md"><ng-template erpCell let-row>{{ row.branchCount }}</ng-template></erp-column>
 * <erp-column id="actions" header="Actions" headerHidden width="fit" align="end"><ng-template erpCell let-row>...</ng-template></erp-column>
 * ```
 *
 *  - `id` names the column. A sortable one sorts by it, or by `sortKey` when the server calls it something else.
 *  - `primary` makes the cells of this column the header of their row (`<th scope="row">`): what a screen reader says to name the row.
 *    One column is primary, usually the first; if several say so, the first counts.
 *  - `align` puts numbers and dates at the end. `hideBelow` takes the column out when the table is narrower than that (`md` is 40rem).
 *  - `width="fit"` keeps the column as narrow as its content, which then does not wrap.
 *  - `headerHidden` keeps the header for a screen reader and takes it off the screen, for a column whose cells say what it is (the actions).
 *  - `note` is a second, quieter line under the header: the name of the supplier whose ID the header is. It wraps, and it is a part of the header.
 *  - `sticky` keeps the column in place while the others scroll under it: the first column of a table with many, which says what each row is. Give
 *    what is in its cells a width that leaves room for the others on a phone.
 */
@Component({
  selector: 'erp-column',
  template: '',
  styles: ':host { display: none; }',
})
export class DataColumn {
  readonly id = input.required<string>();
  readonly header = input.required<string>();
  readonly sortable = input(false, { transform: booleanAttribute });
  readonly sortKey = input<string | undefined>(undefined);
  readonly primary = input(false, { transform: booleanAttribute });
  readonly align = input<ColumnAlign>('start');
  readonly hideBelow = input<ColumnBreakpoint | undefined>(undefined);
  readonly width = input<ColumnWidth>('auto');
  readonly headerHidden = input(false, { transform: booleanAttribute });
  readonly note = input<string | undefined>(undefined);
  readonly sticky = input(false, { transform: booleanAttribute });

  /** What draws the cells. */
  readonly cell = contentChild(DataCell);
  /** What draws the cells of the rows under the table. */
  readonly footerCell = contentChild(DataFooterCell);
}
