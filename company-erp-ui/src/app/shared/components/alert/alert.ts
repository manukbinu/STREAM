import { Component, booleanAttribute, computed, inject, input, output } from '@angular/core';
import { UI_TEXT } from '../../ui-text';
import { IconButton } from '../button/icon-button';
import { Icon } from '../icon/icon';
import type { IconName } from '../icon/icons';

export type AlertTone = 'info' | 'success' | 'warning' | 'danger';

const ICON: Record<AlertTone, IconName> = {
  info: 'info',
  success: 'circle-check',
  warning: 'triangle-alert',
  danger: 'circle-alert',
};

/**
 * A message that belongs to the page rather than to a moment: a form-level error, a notice that something is read-only, a
 * confirmation that stays. (A message that comes and goes is a toast.)
 *
 * Warnings and errors are announced to screen readers as they appear (`role="alert"`); information and success are announced
 * politely (`role="status"`). Colour is never the only signal: every tone has its own icon.
 *
 * The alert does not remove itself: with `dismissible`, handle `(dismissed)` and stop rendering it.
 */
@Component({
  selector: 'erp-alert',
  imports: [Icon, IconButton],
  templateUrl: './alert.html',
  styleUrl: './alert.scss',
})
export class Alert {
  protected readonly text = inject(UI_TEXT);

  readonly tone = input<AlertTone>('info');
  readonly heading = input<string | undefined>(undefined);
  readonly dismissible = input(false, { transform: booleanAttribute });

  readonly dismissed = output<void>();

  protected readonly icon = computed(() => ICON[this.tone()]);
  protected readonly role = computed(() => (this.tone() === 'danger' || this.tone() === 'warning' ? 'alert' : 'status'));
}
