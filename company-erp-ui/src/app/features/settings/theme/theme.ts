import { Component, computed, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { BRAND_PRESETS, ThemeService, type EffectsLevel, type ThemeMode } from '@erp/theme';
import { Alert, Button, Card, Page, PageHeader, RadioGroup, SegmentedControl, StatusBadge, type RadioOption, type SegmentedOption } from '@erp/ui';
import { AppearanceActions } from '../appearance-actions/appearance-actions';

const MODES: readonly SegmentedOption<ThemeMode>[] = [
  { value: 'light', label: 'Light', icon: 'sun' },
  { value: 'dark', label: 'Dark', icon: 'moon' },
  { value: 'system', label: 'Match my device', icon: 'monitor' },
];

const EFFECTS: readonly SegmentedOption<EffectsLevel>[] = [
  { value: 'full', label: 'Full' },
  { value: 'reduced', label: 'Reduced' },
  { value: 'off', label: 'Off' },
];

const SWATCHES: readonly RadioOption<string>[] = BRAND_PRESETS.map((preset) => ({ value: preset.seed, label: preset.name, color: preset.seed }));

/**
 * Settings, Theme: light or dark, the brand colour and how many effects the interface uses. Everything changes live, for the whole
 * application, as a preview; Save keeps it on the person's account.
 */
@Component({
  selector: 'erp-theme-page',
  imports: [FormsModule, Alert, AppearanceActions, Button, Card, Page, PageHeader, RadioGroup, SegmentedControl, StatusBadge],
  templateUrl: './theme.html',
  styleUrl: './theme.scss',
})
export class ThemePage {
  protected readonly theme = inject(ThemeService);

  protected readonly modes = MODES;
  protected readonly effects = EFFECTS;
  protected readonly swatches = SWATCHES;
  /** The built-in brand colour is the first preset: choosing it is the same as choosing nothing. */
  protected readonly colour = computed(() => this.theme.primarySeed() ?? BRAND_PRESETS[0].seed);

  protected chooseColour(seed: string): void {
    this.theme.setPrimarySeed(seed === BRAND_PRESETS[0].seed ? null : seed);
  }
}
