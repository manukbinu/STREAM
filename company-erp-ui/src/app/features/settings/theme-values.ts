import type { PreferenceKey } from '@erp/core';
import { preferencesFromAppearance } from '@erp/layout';
import type { AppearanceSettings } from '@erp/theme';
import { THEME_KEYS } from './appearance-settings';
import type { SettingsTheme } from './settings-models';

const COLOUR = /^#[0-9a-f]{6}$/i;

/** The settings of a theme that are colours, in the order of the swatches. */
const COLOUR_KEYS: readonly PreferenceKey[] = ['appearance.primary', 'appearance.secondary', 'appearance.accent', 'appearance.background', 'appearance.text'];

/** What a theme keeps of an appearance: the colour theme, the depth, the effects and the colours that were chosen. A colour nobody chose is not in it. */
export function themeValuesOf(settings: AppearanceSettings): Record<string, string> {
  const preferences = preferencesFromAppearance(settings);
  const values: Record<string, string> = {};
  for (const key of THEME_KEYS) {
    const value = preferences[key];
    if (value !== undefined) {
      values[key] = value;
    }
  }
  return values;
}

/** What applying a theme does. */
export interface ThemeApplication {
  /** Every setting a theme may hold, each as the theme says, or, where the theme says nothing (a colour it does not have), as it is when nothing is chosen. */
  readonly changes: Readonly<Partial<Record<PreferenceKey, string | null>>>;
  /** What the organization has set for everybody, which the theme says something else about: it stays as it is. */
  readonly kept: readonly PreferenceKey[];
}

/**
 * What putting a theme on screen changes. A theme is a whole look, so a colour it does not have is not left as it was: it goes back to what it is when
 * nothing is chosen (`base`: the organization's colour, or none). A setting the organization has locked is not changed.
 */
export function themeApplication(theme: SettingsTheme, base: (key: PreferenceKey) => string | null, isLocked: (key: PreferenceKey) => boolean): ThemeApplication {
  const changes: Partial<Record<PreferenceKey, string | null>> = {};
  const kept: PreferenceKey[] = [];
  for (const key of THEME_KEYS) {
    const value = theme.values[key];
    if (isLocked(key)) {
      if (value !== undefined) {
        kept.push(key);
      }
      continue;
    }
    changes[key] = value ?? base(key);
  }
  return { changes, kept };
}

/** The colours a theme is made of, for its swatches: only what is a colour. */
export function swatchesOf(theme: SettingsTheme): readonly string[] {
  return COLOUR_KEYS.flatMap((key) => {
    const value = theme.values[key];
    return value !== undefined && COLOUR.test(value) ? [value] : [];
  });
}
