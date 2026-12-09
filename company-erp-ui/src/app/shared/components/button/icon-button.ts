import { Component, booleanAttribute, input, output } from '@angular/core';
import type { DeniedBehavior } from '../../permissions/permission';
import type { IconName } from '../icon/icons';
import { Button, type ButtonSize, type ButtonType, type ButtonVariant } from './button';

/**
 * A button that shows only an icon. Its `label` is required because it is the button's whole accessible name.
 * For the standard actions (close, refresh, ...) prefer the named action buttons.
 */
@Component({
  selector: 'erp-icon-button',
  imports: [Button],
  template: `
    <erp-button
      [iconOnly]="true"
      [icon]="icon()"
      [label]="label()"
      [variant]="variant()"
      [size]="size()"
      [type]="type()"
      [disabled]="disabled()"
      [loading]="loading()"
      [pressed]="pressed()"
      [permission]="permission()"
      [whenDenied]="whenDenied()"
      (action)="action.emit($event)"
    />
  `,
  // The wrapper adds no box of its own, so the button lays out exactly as if it were written directly.
  styles: ':host { display: contents; }',
})
export class IconButton {
  readonly icon = input.required<IconName>();
  readonly label = input.required<string>();
  readonly variant = input<ButtonVariant>('ghost');
  readonly size = input<ButtonSize>('md');
  readonly type = input<ButtonType>('button');
  readonly disabled = input(false, { transform: booleanAttribute });
  readonly loading = input(false, { transform: booleanAttribute });
  readonly pressed = input<boolean | undefined>(undefined);
  readonly permission = input<string | undefined>(undefined);
  readonly whenDenied = input<DeniedBehavior | undefined>(undefined);

  readonly action = output<MouseEvent>();
}
