import { Component, input } from '@angular/core';
import { Button } from '../components/button/button';
import { ActionButtonBase } from './action-button-base';
import type { ActionName } from './action-presets';

/**
 * Any standard action, chosen by name: `<erp-action-button preset="delete" />`. Use it when the action is data (built from a
 * list or a permission manifest). Where the action is known when writing the template, use its named button instead,
 * for example `<erp-delete-button />`.
 */
@Component({
  selector: 'erp-action-button',
  imports: [Button],
  templateUrl: './action-button.html',
  // The wrapper adds no box of its own, so the button lays out exactly as if it were written directly.
  styles: ':host { display: contents; }',
})
export class ActionButton extends ActionButtonBase {
  readonly preset = input.required<ActionName>();

  protected readonly presetName = this.preset;
}
