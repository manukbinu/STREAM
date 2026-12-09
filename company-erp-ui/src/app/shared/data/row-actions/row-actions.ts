import { Component, computed, inject, input, output } from '@angular/core';
import { IconButton } from '../../components/button/icon-button';
import type { IconName } from '../../components/icon/icons';
import { MenuButton, type MenuItem } from '../../overlays/menu-button/menu-button';
import { Tooltip } from '../../overlays/tooltip/tooltip';
import { PERMISSION_CHECKER, PERMISSION_DENIED_BEHAVIOR, type DeniedBehavior } from '../../permissions/permission';
import { UI_TEXT } from '../../ui-text';
import { wholeNumber } from '../format';

/** One thing a person can do with a row of a list: Edit, View, Deactivate, Delete. */
export interface RowAction {
  /** What `(action)` reports. Unique among the row's actions. */
  readonly id: string;
  /** What it is called: "Edit". The row's name is added to it for the accessible name ("Edit, Acme Ltd"). */
  readonly label: string;
  readonly icon: IconName;
  /** The permission code the person needs. Without it the action is hidden, or shown switched off if the policy says so (see `PERMISSION_DENIED_BEHAVIOR`). */
  readonly permission?: string;
  /** `danger` is for what removes or ends something: it is drawn in the danger colour, with its icon and its words, never colour alone. */
  readonly tone?: 'default' | 'danger';
  /** Switched off for now. Give the reason as text ("It has branches") and it is what the person is told when they point at it. */
  readonly disabled?: boolean | string;
  /** Not there at all, as when an action does not apply to this row (Restore on a row that is not deleted). */
  readonly hidden?: boolean;
}

/** An action as it is, for this person and this row. */
interface Shown {
  readonly action: RowAction;
  /** "Edit, Acme Ltd". */
  readonly name: string;
  readonly disabled: boolean;
  /** Why it is switched off, when someone said; `''` otherwise. */
  readonly reason: string;
  /** What the pointer is told: why the action is switched off, or else what it is. */
  readonly tooltip: string;
  readonly variant: 'ghost' | 'danger';
}

/**
 * What can be done with a row, at its end: the first few actions as icon buttons that say what they are when the pointer rests on them,
 * the rest in a "More actions" menu. The names the screen reader hears include the row ("Edit, Acme Ltd"), because a list is a column
 * of the same buttons.
 *
 * ```html
 * <erp-row-actions [actions]="actionsOf(company)" [context]="company.name" (action)="run($event, company)" />
 * ```
 *
 *  - **Permission-aware, as the action buttons are.** An action with a `permission` the person does not have is hidden, or shown switched
 *    off with "You do not have permission to do this." when the application's policy (`PERMISSION_DENIED_BEHAVIOR`, or `whenDenied` here)
 *    says so. The backend decides in the end.
 *  - **A switched-off action never fires.** With a reason (`disabled: 'It has branches'`) the reason is what the tooltip says, and what a
 *    screen reader hears as the button's description.
 *  - **Order matters.** The first `inlineCount` (2) shown actions are the buttons; put the ones used most first and the destructive ones last,
 *    where, in the menu, they are set apart by a line. A menu cannot show a tooltip, so the reason an entry there is switched off is written
 *    under its name.
 *  - Every button is a stop in the Tab order, in the order they are written; the menu is the library's menu button.
 *
 * Pass the same array while nothing about the row has changed: it is read again whenever it is a new one.
 */
@Component({
  selector: 'erp-row-actions',
  imports: [IconButton, MenuButton, Tooltip],
  templateUrl: './row-actions.html',
  styleUrl: './row-actions.scss',
})
export class RowActions {
  private readonly checker = inject(PERMISSION_CHECKER);
  private readonly defaultDenied = inject(PERMISSION_DENIED_BEHAVIOR);
  protected readonly text = inject(UI_TEXT);

  readonly actions = input<readonly RowAction[]>([]);
  /** The name of the row ("Acme Ltd"), which is added to the name of each action for the screen reader. */
  readonly context = input<string | undefined>(undefined);
  /** How many of the actions are buttons; the rest are in the menu. 0 puts them all in the menu. */
  readonly inlineCount = input(2, { transform: wholeNumber(2, 0) });
  /** What happens to an action the person may not do, instead of the application's policy. */
  readonly whenDenied = input<DeniedBehavior | undefined>(undefined);

  /** The `id` of the action the person chose. Never one that is switched off. */
  readonly action = output<string>();

  /** The actions this person sees for this row, in order. */
  private readonly shown = computed<readonly Shown[]>(() => {
    const context = this.context();
    const shown: Shown[] = [];

    for (const action of this.actions()) {
      if (action.hidden) {
        continue;
      }

      const denied = action.permission !== undefined && !this.checker.can(action.permission);
      if (denied && (this.whenDenied() ?? this.defaultDenied) === 'hide') {
        continue;
      }

      const reason = denied ? this.text.noPermission : typeof action.disabled === 'string' ? action.disabled.trim() : '';
      const disabled = denied || action.disabled === true || typeof action.disabled === 'string';
      shown.push({
        action,
        name: context ? `${action.label}, ${context}` : action.label,
        disabled,
        reason: disabled ? reason : '',
        tooltip: disabled && reason !== '' ? reason : action.label,
        variant: action.tone === 'danger' ? 'danger' : 'ghost',
      });
    }
    return shown;
  });

  protected readonly inline = computed(() => this.shown().slice(0, this.inlineCount()));
  private readonly rest = computed(() => this.shown().slice(this.inlineCount()));
  protected readonly hasMenu = computed(() => this.rest().length > 0);
  protected readonly moreLabel = computed(() => {
    const context = this.context();
    return context ? `${this.text.rowActionsMore}, ${context}` : this.text.rowActionsMore;
  });

  protected readonly menuItems = computed<readonly MenuItem[]>(() =>
    this.rest().map((item, index, all) => ({
      id: item.action.id,
      label: item.action.label,
      // A menu cannot show a tooltip, so the reason an entry is switched off is written under its name.
      description: item.reason === '' ? undefined : item.reason,
      icon: item.action.icon,
      disabled: item.disabled,
      tone: item.action.tone ?? 'default',
      // What removes something is set apart from what does not, as the menu does for "Log out".
      separatorBefore: item.action.tone === 'danger' && index > 0 && all[index - 1].action.tone !== 'danger',
    })),
  );

  protected run(id: string): void {
    // The buttons and the menu do not fire what is switched off; this is the last line, for whatever else may call.
    const found = this.shown().find((item) => item.action.id === id);
    if (found !== undefined && !found.disabled) {
      this.action.emit(id);
    }
  }
}
