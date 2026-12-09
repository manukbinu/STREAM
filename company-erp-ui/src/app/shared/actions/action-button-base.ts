import { booleanAttribute, computed, Directive, input, output } from '@angular/core';
import type { DeniedBehavior } from '../permissions/permission';
import type { ButtonSize } from '../components/button/button';
import { ACTION_PRESETS, type ActionName, type ActionPreset } from './action-presets';

/** For a named button: the preset it is, as the function the base class expects. */
export const fixed = (name: ActionName) => () => name;

/**
 * What every action button has in common: the inputs that make sense for any of them, and the preset that decides the rest.
 * A named button (`erp-save-button`) fixes the preset; the generic `erp-action-button` takes it as an input.
 * Both render through action-button.html, so they cannot differ.
 */
@Directive()
export abstract class ActionButtonBase {
  /** Which preset this button is. */
  protected abstract readonly presetName: () => ActionName;

  readonly size = input<ButtonSize>('md');
  readonly loading = input(false, { transform: booleanAttribute });
  readonly disabled = input(false, { transform: booleanAttribute });
  readonly permission = input<string | undefined>(undefined);
  readonly whenDenied = input<DeniedBehavior | undefined>(undefined);
  /** Overrides the accessible name, e.g. "Delete company Acme" when a table has a Delete button on every row. */
  readonly label = input<string | undefined>(undefined);

  /** The button was pressed while it was usable. */
  readonly action = output<MouseEvent>();

  protected readonly definition = computed<ActionPreset>(() => ACTION_PRESETS[this.presetName()]);
  protected readonly accessibleName = computed(() => this.label() ?? (this.definition().iconOnly ? this.definition().label : undefined));
}
