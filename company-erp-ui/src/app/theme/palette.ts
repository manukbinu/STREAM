// The palette: every colour the interface is made of, resolved for one theme from the person's seed colours (docs/adr/0013, 0034).
//
// Like color.ts this file is deliberately pure (erasable TypeScript, no DOM, no Angular), so the same code runs in the browser, in the unit
// tests and, through Node's type stripping, in the build-time audit (tools/theme-palette.test.mjs), which proves that what is derived here is
// readable for a whole grid of seed colours and that the built-in colours below are exactly the ones in tokens/_primitives.scss.
//
// The five seeds a person can choose are `primary`, `secondary`, `accent`, `background` and `text`. The status colours (success, warning,
// danger, info) are never chosen; their tones are only moved, as every tone is, so that they stay readable on the person's own background.
//
//   - Without a background seed the surfaces are the built-in ones, and nothing about them is written: the stylesheet's own colours apply.
//   - With one, the page is that colour. Its `family` (light or dark: whichever reads better with dark text) decides the theme, whatever the
//     mode says, because every other colour of the interface (shadows, glass, status tones) has to be the set designed for that lightness.
//     The other surfaces, the text colours, the boundary of a control and every hue's tones are derived from it, so that they read on it.
//   - A text seed is the body text, as chosen. The quieter text colours (muted, disabled) and the one that reads on it (inverse) are derived.

import {
  BLACK,
  MIN_FILL_CONTRAST,
  SUBTLE_TINT,
  SURFACE,
  TEXT_SURFACE,
  TEXT_TARGET,
  UI_TARGET,
  WHITE,
  contrastRatio,
  deriveBrandTones,
  ensureContrast,
  isLight,
  mix,
  parseHex,
  rgbChannels,
  toHex,
  type BrandTones,
  type Rgb,
} from './color';

export const THEMES = ['light', 'dark'] as const;
export type ThemeName = (typeof THEMES)[number];

/** Every hue the interface has tones for, in the order the tokens list them. Only the first three can be chosen. */
export const HUES = ['primary', 'secondary', 'accent', 'success', 'warning', 'danger', 'info'] as const;
export type Hue = (typeof HUES)[number];

/** The five colours a person can choose. */
export const SEED_ROLES = ['primary', 'secondary', 'accent', 'background', 'text'] as const;
export type SeedRole = (typeof SEED_ROLES)[number];

/** The chosen colours as `#rrggbb`; `null` keeps the built-in one. */
export type Seeds = Readonly<Record<SeedRole, string | null>>;

export const NO_SEEDS: Seeds = { primary: null, secondary: null, accent: null, background: null, text: null };

/** The tones every hue has. */
export const TONES = ['fill', 'hover', 'active', 'on', 'text'] as const;
export type Tone = (typeof TONES)[number];

/** The built-in seed of each hue: what tokens/_brand.scss derives its tones from (the audit proves it). */
export const BUILT_IN_SEEDS: Readonly<Record<Hue, string>> = {
  primary: '#2563eb',
  secondary: '#7c3aed',
  accent: '#0d9488',
  success: '#15803d',
  warning: '#d97706',
  danger: '#dc2626',
  info: '#0369a1',
};

const rgb = (hex: string): Rgb => parseHex(hex) as Rgb;
/** How much of a chosen secondary or accent colour the canvas's glow of it keeps (the rest is the page). */
const GLOW_STRENGTH = 0.6;
/** A colour as it will be written to CSS: whole channels, so that contrast is measured on what is really shown. */
const snap = (color: Rgb): Rgb => rgb(toHex(color));

/** The glass layer's own alpha at its most translucent (`--erp-glass-alpha` with no opacity added), and how far the canvas's tints can move what is behind it. */
export const GLASS = {
  light: { alpha: 0.58, shift: 0.24 },
  dark: { alpha: 0.62, shift: 0.3 },
} as const;

/**
 * The glass of the sidebar and the top bar at its worst, for a page `bg` with glass of colour `glass`: the page with the canvas's tints at their strongest
 * (a tint moves the page by at most its strength, 26 % and a little more where two overlap, towards black on a light page and towards white on a dark one),
 * and the glass at its most translucent over it. It is deliberately a little worse than any single real tint: whatever colours a person chooses, text and
 * fills that read on this read on the glass. tools/theme-tokens.test.mjs measures the real tints of the built-in colours on the real glass.
 */
export function glassWorst(family: ThemeName, bg: Rgb, glass: Rgb): Rgb {
  const { alpha, shift } = GLASS[family];
  const backdrop = mix(bg, family === 'light' ? BLACK : WHITE, shift);
  return snap(mix(backdrop, glass, alpha));
}

/** The surfaces that hold things, and the two the brand tones are guaranteed against (see `SURFACE` and `TEXT_SURFACE` in color.ts). */
export interface Surfaces {
  /** The page. */
  readonly bg: Rgb;
  /** The flat reading surface: tables, long text. */
  readonly surface: Rgb;
  /** Neumorphic controls and cards. */
  readonly raised: Rgb;
  /** Inset wells: inputs. */
  readonly sunken: Rgb;
  /** The least favourable surface a fill sits on. */
  readonly reference: Rgb;
  /** The least favourable surface brand-coloured text sits on. */
  readonly referenceText: Rgb;
  /**
   * The glass of the sidebar and the top bar at its worst: translucent, over the page with the canvas's tints at their strongest (see `glassWorst`).
   * Text and fills have to read on it as well as on the surfaces.
   */
  readonly glass: Rgb;
}

export interface TextColours {
  readonly text: Rgb;
  readonly muted: Rgb;
  readonly disabled: Rgb;
  /** What reads on the text colour used as a fill (a tooltip). */
  readonly inverse: Rgb;
}

/** The built-in surfaces and text, as tokens/_primitives.scss and tokens/_semantic.scss define them (the audit proves they agree). */
export const DEFAULT_SURFACES: Readonly<Record<ThemeName, Surfaces>> = {
  light: {
    bg: rgb('#e8edf5'),
    surface: rgb('#ffffff'),
    raised: rgb('#eef2f7'),
    sunken: rgb('#e1e7f0'),
    reference: SURFACE.light,
    referenceText: TEXT_SURFACE.light,
    glass: glassWorst('light', rgb('#e8edf5'), WHITE),
  },
  dark: {
    bg: rgb('#0f1626'),
    surface: rgb('#131b2c'),
    raised: rgb('#222d45'),
    sunken: rgb('#0c1220'),
    reference: SURFACE.dark,
    referenceText: TEXT_SURFACE.dark,
    glass: glassWorst('dark', rgb('#0f1626'), rgb('#182135')),
  },
};

export const DEFAULT_TEXT: Readonly<Record<ThemeName, TextColours>> = {
  light: { text: rgb('#131b2c'), muted: rgb('#4d5b75'), disabled: rgb('#9aa8c0'), inverse: rgb('#ffffff') },
  dark: { text: rgb('#f6f8fb'), muted: rgb('#9aa8c0'), disabled: rgb('#4d5b75'), inverse: rgb('#131b2c') },
};

/** The built-in boundary of a control (3:1 on every surface) and the colours of a disabled control. */
export const DEFAULT_EXTRAS: Readonly<Record<ThemeName, { readonly borderStrong: Rgb; readonly disabledBg: Rgb; readonly disabledBorder: Rgb }>> = {
  light: { borderStrong: rgb('#6b7a94'), disabledBg: rgb('#eef2f7'), disabledBorder: rgb('#e1e7f0') },
  dark: { borderStrong: rgb('#6b7a94'), disabledBg: rgb('#1a2438'), disabledBorder: rgb('#26324a') },
};

/** Everything resolved for one theme. */
export interface ResolvedPalette {
  /** The theme the colours are for. With a background seed it is the background's own family, whatever was asked for. */
  readonly theme: ThemeName;
  /** The page background is the person's own: every colour below is derived from it. */
  readonly custom: boolean;
  readonly surfaces: Surfaces;
  readonly text: TextColours;
  readonly borderStrong: Rgb;
  readonly disabledBg: Rgb;
  readonly disabledBorder: Rgb;
  /** The colour of a neumorphic shadow on a light page (tinted by the page), `null` where the stylesheet's own applies. */
  readonly shade: Rgb | null;
  /**
   * The colour of the glass of a page with a background of its own, `null` where the stylesheet's own applies. It is written for a light page too, so
   * that a region of the other theme inside the page (the UI kit has them) has the page's glass, which is what its text was chosen to read on.
   */
  readonly glass: Rgb | null;
  /**
   * The colours of the second and third glow of the canvas where the person chose a secondary or an accent colour: the hue's fill, softened towards the page
   * so that whatever is chosen (black, white) does not take the glass over it out of what text can read on. `null` keeps the stylesheet's own glow.
   */
  readonly glow: { readonly secondary: Rgb | null; readonly accent: Rgb | null };
  readonly hues: Readonly<Record<Hue, BrandTones>>;
}

/** A seed as a colour, or `null` for none (and for anything that is not a colour). */
export function parseSeed(value: string | null | undefined): Rgb | null {
  return typeof value === 'string' ? parseHex(value) : null;
}

/** Which theme a custom page background belongs to: `null` when there is none. */
export function familyOf(seeds: Seeds): ThemeName | null {
  const background = parseSeed(seeds.background);
  return background === null ? null : isLight(background) ? 'light' : 'dark';
}

/** The surfaces for a page of this colour, in the order that the built-in light and dark surfaces have (the audit proves it holds for both). */
function deriveSurfaces(bg: Rgb, family: ThemeName): Omit<Surfaces, 'reference' | 'referenceText' | 'glass'> {
  const base = snap(bg);
  return family === 'light'
    ? { bg: base, surface: WHITE, raised: snap(mix(base, WHITE, 0.25)), sunken: snap(mix(base, BLACK, 0.035)) }
    : { bg: base, surface: snap(mix(base, WHITE, 0.025)), raised: snap(mix(base, WHITE, 0.11)), sunken: snap(mix(base, BLACK, 0.22)) };
}

/** Moves a surface towards the page until `text` reads on it; the page itself is where it stops. */
function pullUntilReadable(surface: Rgb, bg: Rgb, text: Rgb): Rgb {
  if (contrastRatio(text, surface) >= TEXT_TARGET) {
    return surface;
  }

  for (let step = 1; step <= 20; step++) {
    const candidate = snap(mix(surface, bg, step / 20));
    if (contrastRatio(text, candidate) >= TEXT_TARGET) {
      return candidate;
    }
  }

  return bg;
}

/**
 * The colour closest to `color` that has at least `target` contrast against every one of `against`. Moving a colour away from one surface can bring
 * it onto another (a white fill that reads on a mid-grey page is invisible on the white card), so it goes round again until nothing moves.
 */
function ensureAgainstAll(color: Rgb, against: readonly Rgb[], target: number): Rgb {
  let current = color;
  for (let round = 0; round < 4; round++) {
    const next = against.reduce((value, surface) => ensureContrast(value, surface, target), current);
    if (toHex(next) === toHex(current)) {
      break;
    }
    current = next;
  }
  return current;
}

/** The lowest contrast `color` has against any of `against`. */
export function leastContrast(color: Rgb, against: readonly Rgb[]): number {
  return Math.min(...against.map((surface) => contrastRatio(color, surface)));
}

/** The surfaces a text colour sits on: the four, and the glass over the canvas. */
export function textSurfaces(surfaces: Surfaces): readonly Rgb[] {
  return [surfaces.bg, surfaces.surface, surfaces.raised, surfaces.sunken, surfaces.glass];
}

/** Resolves the seeds for a theme. Pure and total: any seeds give a palette (whether it is readable is `checkAppearance`'s question). */
export function resolvePalette(seeds: Seeds, theme: ThemeName): ResolvedPalette {
  const background = parseSeed(seeds.background);
  const textSeed = parseSeed(seeds.text);

  let surfaces: Surfaces = DEFAULT_SURFACES[theme];
  let family: ThemeName = theme;
  let extras = DEFAULT_EXTRAS[theme];
  let shade: Rgb | null = null;
  let glass: Rgb | null = null;
  let text: TextColours = DEFAULT_TEXT[theme];

  if (background !== null) {
    family = isLight(background) ? 'light' : 'dark';
    const raw = deriveSurfaces(background, family);

    const glassFill = family === 'dark' ? snap(mix(raw.bg, WHITE, 0.045)) : WHITE;
    const worstGlass = glassWorst(family, raw.bg, glassFill);

    // The body text: as chosen, or the built-in one moved just far enough to read on the page and on the glass over it.
    const ink = textSeed ?? ensureAgainstAll(DEFAULT_TEXT[family].text, [raw.bg, worstGlass], TEXT_TARGET);
    // A surface lighter (or darker) than the page than the text can read on is brought back to what it can.
    const surface = pullUntilReadable(raw.surface, raw.bg, ink);
    const raised = pullUntilReadable(raw.raised, raw.bg, ink);
    const sunken = pullUntilReadable(raw.sunken, raw.bg, ink);
    surfaces = {
      bg: raw.bg,
      surface,
      raised,
      sunken,
      reference: family === 'light' ? raw.bg : surface,
      referenceText: family === 'light' ? raw.bg : raised,
      glass: worstGlass,
    };

    const holders = textSurfaces(surfaces);
    text = deriveText(ink, raw.bg, holders, family);
    extras = {
      borderStrong: snap(ensureAgainstAll(mix(ink, raw.bg, 0.5), holders, UI_TARGET)),
      disabledBg: family === 'light' ? raised : snap(mix(raw.bg, WHITE, 0.06)),
      disabledBorder: family === 'light' ? sunken : snap(mix(raw.bg, WHITE, 0.14)),
    };
    shade = family === 'light' ? snap(mix(raw.bg, BLACK, 0.3)) : null;
    glass = glassFill;
  } else if (textSeed !== null) {
    text = deriveText(textSeed, surfaces.bg, textSurfaces(surfaces), theme);
  }

  const hues = {} as Record<Hue, BrandTones>;
  for (const hue of HUES) {
    const chosen = hue === 'primary' || hue === 'secondary' || hue === 'accent' ? parseSeed(seeds[hue]) : null;
    hues[hue] = deriveHue(chosen ?? rgb(BUILT_IN_SEEDS[hue]), surfaces, background !== null);
  }

  return {
    theme: family,
    custom: background !== null,
    surfaces,
    text,
    borderStrong: extras.borderStrong,
    disabledBg: extras.disabledBg,
    disabledBorder: extras.disabledBorder,
    shade,
    glass,
    glow: {
      secondary: parseSeed(seeds.secondary) === null ? null : snap(mix(surfaces.bg, rgb(hues.secondary.fill), GLOW_STRENGTH)),
      accent: parseSeed(seeds.accent) === null ? null : snap(mix(surfaces.bg, rgb(hues.accent.fill), GLOW_STRENGTH)),
    },
    hues,
  };
}

/**
 * The tones of a hue on these surfaces. The built-in surfaces are the ones `deriveBrandTones` is measured against (see `SURFACE` in color.ts: the
 * least favourable of them is the reference, and the audit proves it). A page of the person's own can be any lightness, so there the fill is brought to
 * where it stands out from every surface it can sit on (the card as well as the page), and the text tone to where it reads on every surface it can sit on.
 */
function deriveHue(seed: Rgb, surfaces: Surfaces, custom: boolean): BrandTones {
  if (!custom) {
    return deriveBrandTones(seed, surfaces.reference, surfaces.referenceText);
  }

  const sits = [surfaces.reference, surfaces.bg, surfaces.surface, surfaces.glass];
  const tones = deriveBrandTones(ensureAgainstAll(seed, sits, MIN_FILL_CONTRAST), surfaces.reference, surfaces.referenceText);
  const subtle = mix(surfaces.referenceText, rgb(tones.fill), SUBTLE_TINT);
  const readsOn = [surfaces.referenceText, surfaces.bg, surfaces.surface, surfaces.raised, surfaces.glass, subtle];
  return { ...tones, text: toHex(ensureAgainstAll(rgb(tones.text), readsOn, TEXT_TARGET)) };
}

/**
 * The quieter text colours for a body text colour: muted is a step towards the page (kept readable on every surface), disabled is further
 * (not required to read, as the WCAG exempts it), and inverse is what reads on the text colour itself.
 */
function deriveText(ink: Rgb, bg: Rgb, holders: readonly Rgb[], family: ThemeName): TextColours {
  const muted = snap(ensureAgainstAll(mix(ink, bg, 0.32), holders, TEXT_TARGET));
  const disabled = snap(mix(ink, bg, 0.62));
  const inverse = snap(ensureContrast(DEFAULT_TEXT[family].inverse, ink, TEXT_TARGET));
  return { text: snap(ink), muted, disabled, inverse };
}

// --- the custom properties -------------------------------------------------------------------------------------------------

/** `--erp-seed-<hue>-<theme>-<tone>`: a hue's tone in a theme. The stylesheet prefers it to the built-in one. */
const toneVariable = (hue: Hue, theme: ThemeName, tone: Tone) => `--erp-seed-${hue}-${theme}-${tone}`;

const TEXT_VARIABLES = ['base', 'muted', 'disabled', 'inverse'] as const;
/** `--erp-seed-text-<theme>-<which>`: a text colour in a theme. */
const textVariable = (theme: ThemeName, which: (typeof TEXT_VARIABLES)[number]) => `--erp-seed-text-${theme}-${which}`;

/** The custom properties of a custom page: one set, whatever the theme (a page with its own background is one theme). `*-rgb` hold `r g b`. */
const SURFACE_COLOUR_VARIABLES = [
  '--erp-seed-bg',
  '--erp-seed-surface',
  '--erp-seed-surface-raised',
  '--erp-seed-surface-sunken',
  '--erp-seed-reference',
  '--erp-seed-reference-text',
  '--erp-seed-border-strong',
  '--erp-seed-disabled-bg',
  '--erp-seed-disabled-border',
] as const;
const SURFACE_CHANNEL_VARIABLES = ['--erp-seed-shade-rgb', '--erp-seed-glass-rgb'] as const;

/** `--erp-seed-glow-<role>-<theme>`: the colour of a glow of the canvas, for a secondary or accent colour the person chose. */
const glowVariable = (role: 'secondary' | 'accent', theme: ThemeName) => `--erp-seed-glow-${role}-${theme}`;

/**
 * Every custom property the engine can write on <html> for the seeds, and nothing else: a fixed list, so that the engine can remove the ones
 * that no longer apply, and the boot script (which has the same patterns) can refuse anything that is not one of them.
 */
export const SEED_VARIABLE_NAMES: readonly string[] = [
  ...HUES.flatMap((hue) => THEMES.flatMap((theme) => TONES.map((tone) => toneVariable(hue, theme, tone)))),
  ...THEMES.flatMap((theme) => TEXT_VARIABLES.map((which) => textVariable(theme, which))),
  ...SURFACE_COLOUR_VARIABLES,
  ...SURFACE_CHANNEL_VARIABLES,
  ...THEMES.flatMap((theme) => [glowVariable('secondary', theme), glowVariable('accent', theme)]),
];

const isChosenHue = (hue: Hue): hue is 'primary' | 'secondary' | 'accent' => hue === 'primary' || hue === 'secondary' || hue === 'accent';

/**
 * The custom properties for the seeds: the tones of each hue the person chose (for both themes, so that switching theme, or the operating
 * system switching it, never needs another derivation), the text colours when the text is chosen, and, for a page with a background of its own,
 * its surfaces and the tones of every hue on them. Empty when no colour is chosen.
 */
export function paletteVariables(seeds: Seeds): Readonly<Record<string, string>> {
  const variables: Record<string, string> = {};
  const custom = parseSeed(seeds.background) !== null;

  for (const theme of THEMES) {
    const palette = resolvePalette(seeds, theme);

    for (const hue of HUES) {
      if (custom || (isChosenHue(hue) && parseSeed(seeds[hue]) !== null)) {
        for (const tone of TONES) {
          variables[toneVariable(hue, theme, tone)] = palette.hues[hue][tone];
        }
      }
    }

    if (palette.glow.secondary !== null) {
      variables[glowVariable('secondary', theme)] = toHex(palette.glow.secondary);
    }
    if (palette.glow.accent !== null) {
      variables[glowVariable('accent', theme)] = toHex(palette.glow.accent);
    }

    if (custom || parseSeed(seeds.text) !== null) {
      variables[textVariable(theme, 'base')] = toHex(palette.text.text);
      variables[textVariable(theme, 'muted')] = toHex(palette.text.muted);
      variables[textVariable(theme, 'disabled')] = toHex(palette.text.disabled);
      variables[textVariable(theme, 'inverse')] = toHex(palette.text.inverse);
    }

    // A page with its own background is the same in both themes, so its surfaces are written once.
    if (custom && theme === 'light') {
      const { surfaces } = palette;
      variables['--erp-seed-bg'] = toHex(surfaces.bg);
      variables['--erp-seed-surface'] = toHex(surfaces.surface);
      variables['--erp-seed-surface-raised'] = toHex(surfaces.raised);
      variables['--erp-seed-surface-sunken'] = toHex(surfaces.sunken);
      variables['--erp-seed-reference'] = toHex(surfaces.reference);
      variables['--erp-seed-reference-text'] = toHex(surfaces.referenceText);
      variables['--erp-seed-border-strong'] = toHex(palette.borderStrong);
      variables['--erp-seed-disabled-bg'] = toHex(palette.disabledBg);
      variables['--erp-seed-disabled-border'] = toHex(palette.disabledBorder);
      if (palette.shade !== null) {
        variables['--erp-seed-shade-rgb'] = rgbChannels(palette.shade);
      }
      if (palette.glass !== null) {
        variables['--erp-seed-glass-rgb'] = rgbChannels(palette.glass);
      }
    }
  }

  return variables;
}
