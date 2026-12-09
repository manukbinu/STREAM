import { SURFACE, TEXT_SURFACE, deriveBrandTones, parseHex, toHex } from './color';

// The appearance settings: the one small, versioned object that describes how the interface looks. Today it holds the theme
// mode, the density, the effects level and the brand colour. The Settings module (Stages 4 and 8) grows it and layers organization defaults and
// locks over it; the user's own choice is always the last layer.
//
// What is stored in the browser is a cache of this object for the next page load, never an authority: the server will own the
// real preferences. The boot script (public/theme-boot.js) reads the same shape, which tools/theme-boot.test.mjs proves.

/** The localStorage key. public/theme-boot.js uses the same literal. */
export const APPEARANCE_STORAGE_KEY = 'erp.appearance';
export const APPEARANCE_VERSION = 1;

/** The attributes the engine sets on <html>; the tokens select on them. */
export const THEME_ATTRIBUTE = 'data-theme';
export const DENSITY_ATTRIBUTE = 'data-density';
export const EFFECTS_ATTRIBUTE = 'data-effects';

export const THEME_MODES = ['light', 'dark', 'system'] as const;
export type ThemeMode = (typeof THEME_MODES)[number];
/** What is actually shown: `system` resolved against the operating system. */
export type ResolvedTheme = Exclude<ThemeMode, 'system'>;

export const DENSITIES = ['comfortable', 'compact'] as const;
export type Density = (typeof DENSITIES)[number];

/**
 * How much depth, blur and translucency the interface uses (docs/adr/0014): `full` is the identity as designed, `reduced` is
 * calmer, `off` is opaque surfaces with plain borders. The operating system's own requests (reduced transparency, more contrast,
 * forced colours) override it in CSS, whatever is chosen here.
 */
export const EFFECT_LEVELS = ['full', 'reduced', 'off'] as const;
export type EffectsLevel = (typeof EFFECT_LEVELS)[number];

/**
 * How large the text is, for the whole interface: every size is in rem, so one number scales them all (docs/ui-library.md). The names
 * are the ones the server stores (`typography.scale`); the number is `--erp-text-scale`, which multiplies the browser's own font size,
 * so a person's browser setting and zoom still apply on top.
 */
export const TEXT_SCALES = ['small', 'default', 'large', 'larger'] as const;
export type TextScale = (typeof TEXT_SCALES)[number];

export const TEXT_SCALE_VALUES: Readonly<Record<TextScale, number>> = { small: 0.875, default: 1, large: 1.125, larger: 1.25 };

/** The custom property the engine writes on <html> for the text size. */
export const TEXT_SCALE_VARIABLE = '--erp-text-scale';

export interface AppearanceSettings {
  readonly version: typeof APPEARANCE_VERSION;
  readonly mode: ThemeMode;
  readonly density: Density;
  readonly effects: EffectsLevel;
  readonly textScale: TextScale;
  /** User-chosen colours as `#rrggbb`; `null` keeps the built-in colour. Only the primary colour can be changed so far. */
  readonly seeds: { readonly primary: string | null };
}

export const DEFAULT_APPEARANCE: AppearanceSettings = {
  version: APPEARANCE_VERSION,
  mode: 'system',
  density: 'comfortable',
  effects: 'full',
  textScale: 'default',
  seeds: { primary: null },
};

const TONES = ['fill', 'hover', 'active', 'on', 'text'] as const;

/** The custom properties the engine writes on <html> for the brand colour: `--erp-seed-primary-<mode>-<tone>`. */
export const SEED_VARIABLE_NAMES: readonly string[] = (['light', 'dark'] as const).flatMap((mode) =>
  TONES.map((tone) => `--erp-seed-primary-${mode}-${tone}`),
);

/** Normalises a user-supplied colour to `#rrggbb`, or `null` if it is not a hex colour. */
export function normalizeSeed(value: unknown): string | null {
  const rgb = typeof value === 'string' ? parseHex(value) : null;
  return rgb ? toHex(rgb) : null;
}

function oneOf<T extends string>(allowed: readonly T[], value: unknown, fallback: T): T {
  return allowed.includes(value as T) ? (value as T) : fallback;
}

/**
 * Reads settings from untrusted input (storage, a server response). It never throws: a field it does not understand falls back
 * to its default, and a different version is ignored altogether until a migration for it exists.
 */
export function parseAppearance(value: unknown): AppearanceSettings {
  if (typeof value !== 'object' || value === null || (value as { version?: unknown }).version !== APPEARANCE_VERSION) {
    return DEFAULT_APPEARANCE;
  }

  const input = value as { mode?: unknown; density?: unknown; effects?: unknown; textScale?: unknown; seeds?: { primary?: unknown } | null };
  return {
    version: APPEARANCE_VERSION,
    mode: oneOf(THEME_MODES, input.mode, DEFAULT_APPEARANCE.mode),
    density: oneOf(DENSITIES, input.density, DEFAULT_APPEARANCE.density),
    effects: oneOf(EFFECT_LEVELS, input.effects, DEFAULT_APPEARANCE.effects),
    // Added after the first release of version 1: settings saved before it have none, which is the default.
    textScale: oneOf(TEXT_SCALES, input.textScale, DEFAULT_APPEARANCE.textScale),
    seeds: { primary: normalizeSeed(input.seeds?.primary) },
  };
}

/**
 * The ten custom properties for a brand colour: its tones on the light surface and on the dark one. Both are written, so
 * switching theme (or the operating system switching it, in `system` mode) never needs another derivation, and a region that
 * scopes its own theme still gets the right tones. Empty when no colour is chosen.
 */
export function seedVariables(seeds: AppearanceSettings['seeds']): Readonly<Record<string, string>> {
  const rgb = seeds.primary ? parseHex(seeds.primary) : null;
  if (!rgb) {
    return {};
  }

  const variables: Record<string, string> = {};
  for (const mode of ['light', 'dark'] as const) {
    const tones = deriveBrandTones(rgb, SURFACE[mode], TEXT_SURFACE[mode]);
    for (const tone of TONES) {
      variables[`--erp-seed-primary-${mode}-${tone}`] = tones[tone];
    }
  }

  return variables;
}

/**
 * The text stored in the browser: the settings plus `cache`, the derived variables, so the boot script can paint the right
 * colours before Angular has started without repeating the colour maths.
 */
export function serializeAppearance(settings: AppearanceSettings): string {
  return JSON.stringify({ ...settings, cache: seedVariables(settings.seeds) });
}
