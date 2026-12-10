import { Component, computed, inject, input } from '@angular/core';
import type { PreferenceKey } from '@erp/core';
import { AppearanceSync } from '@erp/layout';
import { settingOf } from '../appearance-settings';
import { SettingField } from '../setting-field/setting-field';

/**
 * One of a person's own settings on a personal screen: the control that chooses it, joined to the live preview. What it shows is what is on screen
 * (`AppearanceSync.current`), what the person chooses is previewed at once (`preview`), and a setting the organization has locked is switched off,
 * with its value.
 */
@Component({
  selector: 'erp-appearance-field',
  imports: [SettingField],
  template: `
    <erp-setting-field
      [setting]="setting()"
      [value]="value()"
      [locked]="locked()"
      [base]="base()"
      [against]="against()"
      [againstLabel]="againstLabel()"
      [note]="note()"
      (valueChange)="choose($event)"
    />
  `,
  styles: ':host { display: block; min-width: 0; }',
})
export class AppearanceField {
  private readonly sync = inject(AppearanceSync);

  readonly key = input.required<PreferenceKey>();
  /** A colour this one has to be read on, as `#rrggbb`. */
  readonly against = input<string | null>(null);
  readonly againstLabel = input<string | undefined>(undefined);
  /** Words under the control instead of what the setting does. */
  readonly note = input<string | undefined>(undefined);

  protected readonly setting = computed(() => settingOf(this.key()));
  protected readonly value = computed(() => this.sync.current()[this.key()] ?? null);
  protected readonly locked = computed(() => this.sync.isLocked(this.key()));
  /** What a colour goes back to when it is cleared: the organization's, or none. */
  protected readonly base = computed(() => this.sync.base(this.key()));

  protected choose(value: string | null): void {
    this.sync.preview(this.key(), value);
  }
}
