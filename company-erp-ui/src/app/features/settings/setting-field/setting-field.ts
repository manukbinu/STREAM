import { Component, booleanAttribute, computed, effect, inject, input, model } from '@angular/core';
import { FONT_FAMILIES, ThemeService } from '@erp/theme';
import { Button, ColorPicker, SegmentedControl, Select } from '@erp/ui';
import type { SettingDefinition } from '../appearance-settings';

/** What a setting says instead of what it does while the organization has set it for everybody. */
export const LOCKED_NOTE = 'Set by your organization';

/** The words, with the value in them where the control cannot show it clearly: a control that is switched off draws the chosen option as faintly as the rest. */
export const lockedNote = (value: string | null): string => (value === null ? LOCKED_NOTE : `${LOCKED_NOTE}: ${value}`);

/**
 * One setting of the Settings module as the control that chooses it, from the table of what the screens know (`appearance-settings.ts`): a few
 * choices side by side, a list of typefaces each in its own face, or a colour. The personal screens and the organization's screen are made of these,
 * so a setting looks and reads the same wherever it is chosen.
 *
 * It holds nothing: `value` is what the screen says it is (`#rrggbb` or a choice; none for a colour nobody chose), and `(valueChange)` is what the
 * person chose. A setting the organization has set for everybody (`locked`) is shown switched off, with its value and the words "Set by your
 * organization: Round" (a control that is switched off shows the chosen option as faintly as the others, so the words say it). A colour that is cleared goes
 * back to `base`: the colour the organization chose, or none.
 */
@Component({
  selector: 'erp-setting-field',
  imports: [Button, ColorPicker, SegmentedControl, Select],
  templateUrl: './setting-field.html',
  styleUrl: './setting-field.scss',
  host: { '[attr.data-locked]': 'locked() ? "" : null' },
})
export class SettingField {
  private readonly theme = inject(ThemeService);

  readonly setting = input.required<SettingDefinition>();
  /** What it is: a choice, or a colour as `#rrggbb`; `null` for none. */
  readonly value = model<string | null>(null);
  /** The organization has set it for everybody. */
  readonly locked = input(false, { transform: booleanAttribute });
  readonly disabled = input(false, { transform: booleanAttribute });
  /** Only shows the value (the person may look and not change). */
  readonly readonly = input(false, { transform: booleanAttribute });
  /** What a colour is when it is cleared: the colour the organization chose, or none. */
  readonly base = input<string | null>(null);
  /** A colour this one has to be read on, as `#rrggbb`: the page that the text colour is for. */
  readonly against = input<string | null>(null);
  readonly againstLabel = input<string | undefined>(undefined);
  /** Words under the control instead of what the setting does: what is wrong with a colour, for one. */
  readonly note = input<string | undefined>(undefined);

  protected readonly options = computed(() => {
    const setting = this.setting();
    return setting.kind === 'colour' ? [] : setting.options;
  });
  protected readonly colour = computed(() => {
    const setting = this.setting();
    return setting.kind === 'colour' ? setting : null;
  });
  /** What the chosen option is called, for a setting that is chosen among options (a colour shows its own). */
  private readonly chosen = computed(() => this.options().find((option) => option.value === this.value())?.label ?? null);
  protected readonly hint = computed(() => (this.locked() ? lockedNote(this.chosen()) : (this.note() ?? this.setting().help)));
  protected readonly off = computed(() => this.locked() || this.disabled());
  /** A colour can be put back to the built-in one when the organization has chosen none. */
  protected readonly clearable = computed(() => this.base() === null && this.value() !== null);
  /** A colour that is not the one the organization chose can be put back to it. */
  protected readonly restorable = computed(() => this.colour() !== null && this.base() !== null && this.value() !== this.base() && !this.off() && !this.readonly());
  /** What the swatch shows while there is no colour. */
  protected readonly fallback = computed(() => this.base() ?? this.colour()?.builtIn ?? null);

  constructor() {
    // A list of typefaces shows each in its own face: their files are brought in (the engine keeps count, and none is fetched before it is drawn).
    effect(() => {
      if (this.setting().kind === 'font') {
        FONT_FAMILIES.forEach((family) => this.theme.loadFont(family));
      }
    });
  }

  protected choose(value: string | null): void {
    this.value.set(value);
  }

  protected chooseColour(value: string | null): void {
    this.value.set(value ?? this.base());
  }

  protected restore(): void {
    this.value.set(this.base());
  }
}
