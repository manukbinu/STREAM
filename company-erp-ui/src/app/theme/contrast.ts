import type { AppearanceSettings } from './appearance';
import {
  MIN_TEXT_CONTRAST,
  MIN_UI_CONTRAST,
  SUBTLE_TINT,
  contrastRatio,
  mix,
  parseHex,
  relativeLuminance,
  toHex,
  type Rgb,
} from './color';
import { HUES, NO_SEEDS, familyOf, resolvePalette, textSurfaces, type Hue, type SeedRole, type Seeds, type ThemeName } from './palette';

// The contrast guard (docs/adr/0034): a combination of colours that cannot be read is never put on the page.
//
// Pure like color.ts and palette.ts, so the Settings screens, the engine and the tests all ask the same question of the same maths. `checkAppearance`
// resolves the colours the settings would show, in the theme (or, for "match my device", both themes) they would show them in, and lists every pair
// that falls short of WCAG 2.2 AA, with the ratio it has and what to do about it. The engine applies a failing combination never: it keeps the last
// one that passed, and a screen shows these issues beside the colours that cause them.

export { MIN_TEXT_CONTRAST, MIN_UI_CONTRAST, contrastRatio, relativeLuminance };

/** The contrast of two `#rrggbb` colours, or `null` when either is not one. Symmetric. */
export function contrastOf(foreground: string, background: string): number | null {
  const a = parseHex(foreground);
  const b = parseHex(background);
  return a !== null && b !== null ? contrastRatio(a, b) : null;
}

/**
 * A ratio as people read it: cut, never rounded up, so that 4.496 does not show as the 4.5 that would pass. `decimals` is 2 for the guard's own
 * report and 1 for the colour picker's "4.8:1".
 */
export function floorRatio(ratio: number, decimals = 2): number {
  const factor = 10 ** decimals;
  return Math.floor(ratio * factor + 1e-9) / factor;
}

/** One pair that does not read. */
export interface ContrastIssue {
  /** Which pair: `text`, `text-muted`, or `<hue>-label`, `<hue>-text`, `<hue>-fill`. Stable, so a screen can point at the colour it belongs to. */
  readonly id: string;
  /** The pair in words: "Text on the background". */
  readonly label: string;
  /** The theme it fails in: a person who follows their device is checked in both. */
  readonly theme: ThemeName;
  /** The worst of the colours the pair is made of, as `#rrggbb`. */
  readonly foreground: string;
  readonly background: string;
  /** The contrast it has, cut to two decimals, and what it needs. */
  readonly ratio: number;
  readonly required: number;
  /** The colours the person can change to put it right. */
  readonly roles: readonly SeedRole[];
  /** What to do, in a few words: "Make the text darker". */
  readonly advice: string;
  /** All of it in a sentence, for a message that has room for one. */
  readonly summary: string;
}

/** The themes a set of colours must read in: the one a page background belongs to, else the chosen mode, else (match my device) both. */
export function themesToCheck(settings: AppearanceSettings): readonly ThemeName[] {
  const family = familyOf(settings.seeds);
  if (family !== null) {
    return [family];
  }
  return settings.mode === 'system' ? ['light', 'dark'] : [settings.mode];
}

const HUE_NAMES: Readonly<Record<Hue, string>> = {
  primary: 'primary',
  secondary: 'secondary',
  accent: 'accent',
  success: 'success',
  warning: 'warning',
  danger: 'danger',
  info: 'info',
};

const CHOSEN: readonly Hue[] = ['primary', 'secondary', 'accent'];

interface Worst {
  readonly ratio: number;
  readonly foreground: Rgb;
  readonly background: Rgb;
}

/** The pair, among `foreground` against each of `backgrounds`, that reads worst. */
function worstOf(pairs: readonly (readonly [Rgb, Rgb])[]): Worst {
  return pairs.reduce<Worst | null>((worst, [foreground, background]) => {
    const ratio = contrastRatio(foreground, background);
    return worst === null || ratio < worst.ratio ? { ratio, foreground, background } : worst;
  }, null) as Worst;
}

/** Which way to move a text colour to read better on a background: darker on a light one, lighter on a dark one. */
function textAdvice(text: Rgb, background: Rgb): string {
  const lighter = relativeLuminance(text) > relativeLuminance(background);
  return lighter ? 'Make the text lighter' : 'Make the text darker';
}

/** Every pair of the colours these settings show that does not reach WCAG 2.2 AA. Empty when the combination reads. */
export function checkAppearance(settings: AppearanceSettings): readonly ContrastIssue[] {
  const themes = themesToCheck(settings);
  const issues: ContrastIssue[] = [];

  const report = (
    id: string,
    label: string,
    theme: ThemeName,
    worst: Worst,
    required: number,
    roles: readonly SeedRole[],
    advice: string,
  ) => {
    if (worst.ratio >= required) {
      return;
    }

    const ratio = floorRatio(worst.ratio);
    const where = themes.length > 1 ? ` in the ${theme} theme` : '';
    issues.push({
      id,
      label,
      theme,
      foreground: toHex(worst.foreground),
      background: toHex(worst.background),
      ratio,
      required,
      roles,
      advice,
      summary: `${label} is ${ratio}:1${where}; ${required}:1 is needed. ${advice}.`,
    });
  };

  for (const theme of themes) {
    const palette = resolvePalette(settings.seeds, theme);
    const { surfaces, text } = palette;
    const holders = textSurfaces(surfaces);

    report(
      'text',
      'Text on the background',
      theme,
      worstOf(holders.map((surface) => [text.text, surface] as const)),
      MIN_TEXT_CONTRAST,
      ['text', 'background'],
      textAdvice(text.text, surfaces.bg),
    );
    report(
      'text-muted',
      'Quiet text on the background',
      theme,
      worstOf(holders.map((surface) => [text.muted, surface] as const)),
      MIN_TEXT_CONTRAST,
      ['text', 'background'],
      textAdvice(text.text, surfaces.bg),
    );

    for (const hue of HUES) {
      // The status colours cannot be chosen: they are only held to account on a background that is the person's own.
      if (!CHOSEN.includes(hue) && !palette.custom) {
        continue;
      }

      const tones = palette.hues[hue];
      const [fill, hover, active, on, ink] = [tones.fill, tones.hover, tones.active, tones.on, tones.text].map((tone) => parseHex(tone) as Rgb);
      const subtle = mix(surfaces.referenceText, fill, SUBTLE_TINT);
      const chosen = CHOSEN.includes(hue);
      const name = HUE_NAMES[hue];
      // On the built-in surfaces only the person's own colour can be the cause. On their own background it is that background as well (and, for a
      // status colour, only that): no tone of any hue reads on a page that is neither light nor dark enough.
      const roles: readonly SeedRole[] = palette.custom ? (chosen ? [hue as SeedRole, 'background'] : ['background']) : [hue as SeedRole];
      const advice = palette.custom ? 'Choose a lighter or darker background colour' : `Choose a different ${name} colour`;

      report(`${hue}-label`, `Text on ${name} buttons`, theme, worstOf([fill, hover, active].map((tone) => [on, tone] as const)), MIN_TEXT_CONTRAST, roles, advice);
      report(
        `${hue}-text`,
        `Text in the ${name} colour`,
        theme,
        worstOf([surfaces.referenceText, surfaces.bg, subtle].map((surface) => [ink, surface] as const)),
        MIN_TEXT_CONTRAST,
        roles,
        advice,
      );
      report(`${hue}-fill`, `${name[0].toUpperCase()}${name.slice(1)} buttons against the background`, theme, worstOf([[fill, surfaces.reference]]), MIN_UI_CONTRAST, roles, advice);
    }
  }

  return issues;
}

/**
 * The same settings with the colours that do not read put back to the built-in ones: each issue names the colours behind it, and if that is not
 * enough, all of them go. Everything that is not a colour is kept. The result always passes `checkAppearance` (the built-in colours do).
 */
export function safeFallback(settings: AppearanceSettings): AppearanceSettings {
  const issues = checkAppearance(settings);
  if (issues.length === 0) {
    return settings;
  }

  const seeds: Record<SeedRole, string | null> = { ...settings.seeds };
  for (const issue of issues) {
    for (const role of issue.roles) {
      seeds[role] = null;
    }
  }

  const repaired: AppearanceSettings = { ...settings, seeds: seeds as Seeds };
  return checkAppearance(repaired).length === 0 ? repaired : { ...settings, seeds: NO_SEEDS };
}
