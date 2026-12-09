import { Component, Directive, TemplateRef, booleanAttribute, contentChild, inject, input, output, signal } from '@angular/core';
import type { IconName } from '../../components/icon/icons';

/**
 * Marks the template that holds what a tab shows: `<ng-template erpTabContent> ... </ng-template>` inside an `erp-tab`. It is a template,
 * and not content written straight into the tab, so that nothing in it is created until the tab is first shown (a form's fields, a request
 * for its data); and it is kept alive from then on, so that what the person typed survives a switch to another tab and back.
 */
@Directive({ selector: 'ng-template[erpTabContent]' })
export class TabContent {
  readonly template = inject<TemplateRef<unknown>>(TemplateRef);
}

/**
 * One tab of an `erp-tabs`: its name and what it shows. It draws nothing itself, and is never put in the page: the tabs put its name in the
 * row and its content in a panel.
 *
 * ```html
 * <erp-tab id="access" label="Access" icon="shield-check" [badge]="roles().length" [error]="accessForm.invalid" (firstShown)="loadAccess()">
 *   <ng-template erpTabContent> ... </ng-template>
 * </erp-tab>
 * ```
 *
 * - `id` names the tab for the application: it is what `[(selected)]` holds, so that a tab can be chosen by an address. It is not the
 *   `id` of an element: the tab itself is never put in the page, and the elements the tabs draw have ids of their own.
 * - `badge` is a short count or word that goes after the label. `error` says something in the tab is wrong: an icon and the words "has
 *   errors" for a screen reader, so it is never colour alone. `disabled` leaves the tab in the row, out of reach.
 * - `(firstShown)` happens once, when the tab is shown for the first time (it is `visited` from then on): a tab that loads its data lazily
 *   starts there.
 */
@Component({
  selector: 'erp-tab',
  template: '',
  styles: ':host { display: none; }',
})
export class Tab {
  readonly id = input.required<string>();
  readonly label = input.required<string>();
  readonly icon = input<IconName | undefined>(undefined);
  /** A short count or word after the label, such as the number of branches. */
  readonly badge = input<string | number | undefined>(undefined);
  readonly disabled = input(false, { transform: booleanAttribute });
  /** Something in the tab is wrong. */
  readonly error = input(false, { transform: booleanAttribute });

  /** The tab was shown for the first time. */
  readonly firstShown = output<void>();

  /** What the tab shows, from its `erpTabContent` template. */
  readonly content = contentChild(TabContent);

  private readonly seen = signal(false);
  /** The tab has been shown at least once, so its content exists. */
  readonly visited = this.seen.asReadonly();

  /** Called by the tabs when this one is the one shown. */
  markShown(): void {
    if (!this.seen()) {
      this.seen.set(true);
      this.firstShown.emit();
    }
  }
}
