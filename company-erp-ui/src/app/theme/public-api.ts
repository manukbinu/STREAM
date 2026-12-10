// Design tokens, the theme engine and the appearance models, imported as '@erp/theme'.
//
// The stylesheets in this folder (tokens/, _base.scss) are the only place, besides the shared library, that may hold colour,
// font-size, shadow and z-index literals. The theme engine is what the Settings screens and the application shell talk to;
// components never do: they read the tokens the engine drives.

import { EnvironmentProviders, inject, provideAppInitializer } from '@angular/core';
import { ThemeService } from './theme';

export {
  BAR_STYLES,
  CONTENT_WIDTHS,
  DEFAULT_APPEARANCE,
  DEFAULT_LAYOUT,
  DEFAULT_NAVBAR,
  DEFAULT_SIDEBAR,
  DENSITIES,
  DEPTH_LEVELS,
  EFFECT_LEVELS,
  FIELD_STYLES,
  FONT_FACES,
  FONT_FAMILIES,
  FONT_WEIGHTS,
  ICON_SCALES,
  NAVBAR_HEIGHTS,
  NAVBAR_POSITIONS,
  RADIUS_SCALES,
  SIDEBAR_POSITIONS,
  SIDEBAR_STATES,
  SURFACE_STYLES,
  TABLE_STYLES,
  TEXT_SCALES,
  TEXT_SCALE_VALUES,
  THEME_MODES,
  normalizeSeed,
  parseAppearance,
  patchAppearance,
  sameAppearance,
  seedVariables,
  themeOf,
  type AppearancePatch,
  type AppearanceSettings,
  type BarStyle,
  type ContentWidth,
  type Density,
  type DepthLevel,
  type EffectsLevel,
  type FieldStyle,
  type FontFace,
  type FontFamily,
  type FontWeight,
  type IconScale,
  type LayoutSettings,
  type NavbarHeight,
  type NavbarPosition,
  type NavbarSettings,
  type RadiusScale,
  type ResolvedTheme,
  type SidebarPosition,
  type SidebarSettings,
  type SidebarState,
  type SurfaceStyle,
  type TableStyle,
  type TextScale,
  type ThemeMode,
} from './appearance';
export { MIN_TEXT_CONTRAST, MIN_UI_CONTRAST, checkAppearance, contrastOf, floorRatio, safeFallback, themesToCheck, type ContrastIssue } from './contrast';
export { BUILT_IN_SEEDS, HUES, NO_SEEDS, SEED_ROLES, type Hue, type SeedRole, type Seeds } from './palette';
export { BACKGROUND_PRESETS, BRAND_PRESETS, TEXT_PRESETS, type BrandPreset } from './brand-presets';
export { APPEARANCE_STORAGE, ThemeService, type AppearanceStorage } from './theme';
export { SIGN_IN_BRAND, type SignInBrand, type SignInPicture } from './sign-in-theme';

/** Starts the theme engine with the application, before the first render, so the page never shows an unthemed frame. */
export function provideTheme(): EnvironmentProviders {
  return provideAppInitializer(() => {
    inject(ThemeService);
  });
}
