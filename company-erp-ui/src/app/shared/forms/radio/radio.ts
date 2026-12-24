import { Component, ElementRef, booleanAttribute, input, output, viewChild } from '@angular/core';

/**
 * One radio button on its own, for choices that are not one under the other: in a table where a row is the question and each column an answer. Where
 * the choices are a list, it is `erp-radio-group`.
 *
 * ```html
 * <erp-radio [name]="'item-' + row.key" [checked]="row.supplier === supplier.id" (chosen)="choose(row, supplier)" [context]="'from ' + supplier.name + ' for ' + row.name">
 *   13.00
 * </erp-radio>
 * ```
 *
 *  - The radios with the same `name` are one group, as they are in HTML: one of them is chosen, one is in the Tab order, and the arrow keys go from one to
 *    the next and choose it. They need not be near each other. The name is the screen's to keep apart from every other group in the window.
 *  - What is written inside it is its label, and a click on it is a click on the radio. `context` is said after it to a screen reader, which does not see the
 *    row and the column: "13.00 from Sample Trading FZE for item 1".
 *  - It holds nothing: `checked` says whether it is the chosen one, and `(chosen)` that a person chose it. Whoever has the choice answers by setting `checked`.
 */
@Component({
  selector: 'erp-radio',
  template: `
    <label class="choice" [attr.data-disabled]="disabled() ? '' : null">
      <!-- The name comes first: a radio that is checked before it is in its group would leave the one that was. -->
      <span class="radio">
        <input #native class="native" type="radio" [name]="name()" [checked]="checked()" [disabled]="disabled()" (change)="chosen.emit()" />
        <span class="dot"></span>
      </span>
      <span class="text"
        ><ng-content />@if (context(); as words) {<span class="hidden"> {{ words }}</span>}</span
      >
    </label>
  `,
  styleUrl: './radio.scss',
})
export class Radio {
  /** The group it belongs to. */
  readonly name = input.required<string>();
  readonly checked = input(false, { transform: booleanAttribute });
  readonly disabled = input(false, { transform: booleanAttribute });
  /** What a screen reader is told after the label, for a radio whose label is only a price or a word. */
  readonly context = input<string | undefined>(undefined);

  /** A person chose it. */
  readonly chosen = output<void>();

  private readonly native = viewChild.required<ElementRef<HTMLInputElement>>('native');

  focus(): void {
    this.native().nativeElement.focus();
  }
}
