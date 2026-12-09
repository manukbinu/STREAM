// Design tokens, the theme engine and the appearance models, imported as '@erp/theme'.
//
// The stylesheets in this folder (tokens/, _base.scss) are the only place, besides the shared library, that may hold colour,
// font-size, shadow and z-index literals. The theme engine is what the Settings screens and the application shell talk to;
// components never do: they read the tokens the engine drives.

import { EnvironmentProviders, inject, provideAppInitializer } from '@angular/core';
import { ThemeService } from './theme';

export {
  DEFAULT_APPEARANCE,
  DENSITIES,
  EFFECT_LEVELS,
  TEXT_SCALES,
  TEXT_SCALE_VALUES,
  THEME_MODES,
  normalizeSeed,
  parseAppearance,
  type AppearanceSettings,
  type Density,
  type EffectsLevel,
  type ResolvedTheme,
  type TextScale,
  type ThemeMode,
} from './appearance';
export { BRAND_PRESETS, type BrandPreset } from './brand-presets';
export { APPEARANCE_STORAGE, ThemeService, type AppearanceStorage } from './theme';

/** Starts the theme engine with the application, before the first render, so the page never shows an unthemed frame. */
export function provideTheme(): EnvironmentProviders {
  return provideAppInitializer(() => {
    inject(ThemeService);
  });
}
