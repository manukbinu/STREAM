import { Component, booleanAttribute, input, model } from '@angular/core';
import { Icon } from '../../components/icon/icon';

/**
 * A part of a page that is shut until a person asks for it: "Technical details", "More options". It is the browser's own disclosure (a `details` with a
 * `summary`), so the keyboard, the screen reader's "expanded" and "collapsed" and Find in page all work with nothing written for them; this gives it the
 * library's look and a model for the state.
 *
 * ```html
 * <erp-disclosure label="Technical details">
 *   <erp-description-list> ... </erp-description-list>
 * </erp-disclosure>
 * ```
 *
 * `[(open)]` holds whether it is open, for a screen that wants to open it itself or to know. What is inside is made when the disclosure is, whether it
 * is open or not (the browser keeps it, hidden): put a template in it with `@if (open())` for what is costly to make.
 *
 * `plain` is for one among other lines, as in the cell of a table: there is no line over it, and its words start where the lines above it do.
 */
@Component({
  selector: 'erp-disclosure',
  imports: [Icon],
  template: `
    <details class="disclosure" [open]="open()" (toggle)="onToggle($event)">
      <summary class="summary">
        <erp-icon class="chevron" name="chevron-right" size="sm" />
        <span class="label">{{ label() }}</span>
      </summary>
      <div class="panel"><ng-content /></div>
    </details>
  `,
  styleUrl: './disclosure.scss',
  host: { '[attr.data-plain]': "plain() ? '' : null" },
})
export class Disclosure {
  /** What the person presses to open it: the name of what is inside. */
  readonly label = input.required<string>();
  readonly open = model(false);
  /** One among other lines: no line over it, and no room of its own at its sides. */
  readonly plain = input(false, { transform: booleanAttribute });

  protected onToggle(event: Event): void {
    this.open.set((event.target as HTMLDetailsElement).open);
  }
}
