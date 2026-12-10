// Colour maths for the theme engine: WCAG contrast, mixing, and the derivation of a usable brand palette from one seed colour.
//
// This file is deliberately pure (no imports, no DOM, erasable TypeScript only) so that the same code runs in the browser, in
// the unit tests and, through Node's type stripping, in the build-time token audit (tools/theme-tokens.test.mjs). That audit
// proves that the default tokens in tokens/_brand.scss are exactly what `deriveBrandTones` produces, so the CSS fallbacks and the
// engine can never drift apart.

/** An sRGB colour, each channel 0 to 255 (fractions allowed while mixing). */
export interface Rgb {
  readonly r: number;
  readonly g: number;
  readonly b: number;
}

export const WHITE: Rgb = { r: 255, g: 255, b: 255 };
export const BLACK: Rgb = { r: 0, g: 0, b: 0 };

/** The dark foreground used on light brand colours. Equal to `--erp-neutral-950` in the tokens. */
export const INK: Rgb = { r: 0x0c, g: 0x12, b: 0x20 };

/**
 * The surface a brand FILL (a button, a selected state) is guaranteed to stand out from: the least favourable one it can sit on.
 * It mirrors `--erp-color-reference` in tokens/_semantic.scss; the token audit fails if the two ever differ.
 *
 * Light: the canvas, which is the darkest light surface a fill sits on. Dark: the flat surface, which is the lightest dark one
 * (a fill is never drawn on a raised control: it is its own surface).
 */
export const SURFACE: Readonly<Record<'light' | 'dark', Rgb>> = {
  light: { r: 0xe8, g: 0xed, b: 0xf5 },
  dark: { r: 0x13, g: 0x1b, b: 0x2c },
};

/**
 * The surface brand-coloured TEXT (a link, an active menu entry) is guaranteed readable on, and the one a subtle tint of the
 * brand colour is mixed over. It mirrors `--erp-color-reference-text`. Text does sit on raised controls and cards, which are lighter
 * than the flat surface on dark, so there the reference is the raised surface.
 */
export const TEXT_SURFACE: Readonly<Record<'light' | 'dark', Rgb>> = {
  light: SURFACE.light,
  dark: { r: 0x22, g: 0x2d, b: 0x45 },
};

/** WCAG 2.2 AA: normal text (1.4.3). */
export const MIN_TEXT_CONTRAST = 4.5;
/**
 * What the derivation aims for on top of the minimum, so that a browser that rounds a colour mix differently from the engine
 * (or an accessibility tool that reads it back as 8-bit channels) still measures at least 4.5:1.
 */
const MARGIN = 0.05;
/** What the derivation of text colours aims for: the AA minimum plus the margin above. */
export const TEXT_TARGET = MIN_TEXT_CONTRAST + MARGIN;
/** WCAG 2.2 AA: user interface components and graphics (1.4.11). */
export const MIN_UI_CONTRAST = 3;
/** What the derivation of boundaries and fills aims for: the AA minimum plus the margin. */
export const UI_TARGET = MIN_UI_CONTRAST + MARGIN;
/** A brand fill is held a little above the AA minimum so that its hover and active states still clear it. */
export const MIN_FILL_CONTRAST = 3.5;

/** How far hover and active move a fill (towards the pole away from its foreground). */
export const HOVER_SHIFT = 0.1;
export const ACTIVE_SHIFT = 0.18;
/** How much of the brand colour tints a "subtle" background. The same 12 % is used by the CSS (`color-mix`). */
export const SUBTLE_TINT = 0.12;

const HEX = /^#(?:[0-9a-f]{3}|[0-9a-f]{6})$/i;

/** Parses `#rgb` or `#rrggbb`; anything else (including named colours and `var()`) is `null`. */
export function parseHex(value: string): Rgb | null {
  const text = value.trim();
  if (!HEX.test(text)) {
    return null;
  }

  const digits = text.slice(1);
  const full = digits.length === 3 ? [...digits].map((digit) => digit + digit).join('') : digits;
  return {
    r: Number.parseInt(full.slice(0, 2), 16),
    g: Number.parseInt(full.slice(2, 4), 16),
    b: Number.parseInt(full.slice(4, 6), 16),
  };
}

/** `#rrggbb`, lower case, channels rounded and clamped. */
export function toHex(color: Rgb): string {
  const channel = (value: number) => Math.round(Math.min(255, Math.max(0, value))).toString(16).padStart(2, '0');
  return `#${channel(color.r)}${channel(color.g)}${channel(color.b)}`;
}

function linear(channel: number): number {
  const value = channel / 255;
  return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
}

/** The colour as it will be written to CSS: rounded to whole channels, so contrast is measured on what is really shown. */
function snap(color: Rgb): Rgb {
  return parseHex(toHex(color)) ?? color;
}

/** WCAG relative luminance, 0 (black) to 1 (white). */
export function relativeLuminance(color: Rgb): number {
  return 0.2126 * linear(color.r) + 0.7152 * linear(color.g) + 0.0722 * linear(color.b);
}

/** WCAG contrast ratio, 1 to 21, symmetric in its arguments. */
export function contrastRatio(a: Rgb, b: Rgb): number {
  const [light, dark] = [relativeLuminance(a), relativeLuminance(b)].sort((x, y) => y - x);
  return (light + 0.05) / (dark + 0.05);
}

/** Whether dark text reads better on this colour than light text does: the colour is a light one. */
export function isLight(color: Rgb): boolean {
  return contrastRatio(INK, color) >= contrastRatio(WHITE, color);
}

/** The channels of a colour as `r g b` (whole numbers), for a custom property that CSS puts inside `rgb(... / alpha)`. */
export function rgbChannels(color: Rgb): string {
  const channel = (value: number) => Math.round(Math.min(255, Math.max(0, value)));
  return `${channel(color.r)} ${channel(color.g)} ${channel(color.b)}`;
}

/**
 * Interpolates in gamma-encoded sRGB, channel by channel, `amount` (0 to 1) of the way from `from` to `to`.
 * This is what CSS `color-mix(in srgb, ...)` does, so the CSS and this code agree.
 */
export function mix(from: Rgb, to: Rgb, amount: number): Rgb {
  return {
    r: from.r + (to.r - from.r) * amount,
    g: from.g + (to.g - from.g) * amount,
    b: from.b + (to.b - from.b) * amount,
  };
}

/**
 * White or the ink colour, whichever reads better on `background`. Not always 4.5:1: on a mid-tone neither does, which is why
 * `deriveBrandTones` moves a fill that falls in that band instead of trusting this alone.
 */
export function readableOn(background: Rgb): Rgb {
  return contrastRatio(WHITE, background) >= contrastRatio(INK, background) ? WHITE : INK;
}

/**
 * The colour closest to `color` that has at least `minimum` contrast against `against`. It moves towards white or black,
 * whichever contrasts more with `against`, in 1 % steps, and stops at the first step that is enough. A colour that already
 * qualifies is returned unchanged.
 */
export function ensureContrast(color: Rgb, against: Rgb, minimum: number): Rgb {
  if (contrastRatio(color, against) >= minimum) {
    return color;
  }

  const pole = contrastRatio(WHITE, against) >= contrastRatio(BLACK, against) ? WHITE : BLACK;
  for (let step = 1; step <= 100; step++) {
    const candidate = snap(mix(color, pole, step / 100));
    if (contrastRatio(candidate, against) >= minimum) {
      return candidate;
    }
  }

  return pole;
}

/** A usable set of colours for one brand colour on one surface. Every member is a ready `#rrggbb` string. */
export interface BrandTones {
  /** The solid colour: buttons, selected states, focus accents. At least 3.5:1 against the surface. */
  readonly fill: string;
  readonly hover: string;
  readonly active: string;
  /** The foreground on `fill`, `hover` and `active`: white or ink, at least 4.5:1 on all three. */
  readonly on: string;
  /** The brand colour as text or an icon on the text surface or on a subtle brand tint: at least 4.5:1 on both. */
  readonly text: string;
}

/**
 * Turns a seed colour into the tones the interface needs on `surface`, guaranteeing WCAG AA by construction. The seed is
 * moved only as far as needed, so a good brand colour is used as it is, and a pale one becomes a deeper version of itself
 * instead of an unreadable button.
 *
 * `textSurface` is the surface the `text` tone is measured on, when it differs from the one the fill is (see TEXT_SURFACE).
 *
 * Neither white nor the ink colour reaches 4.5:1 on a mid-tone fill, so the fill is moved far enough for the label colour that
 * needs the smaller move and still stands out from the surface.
 */
export function deriveBrandTones(seed: Rgb, surface: Rgb, textSurface: Rgb = surface): BrandTones {
  const base = ensureContrast(seed, surface, MIN_FILL_CONTRAST);
  const options = [WHITE, INK].map((on) => ({ on, fill: ensureContrast(base, on, MIN_TEXT_CONTRAST + MARGIN) }));
  const standsOut = options.filter((option) => contrastRatio(option.fill, surface) >= MIN_FILL_CONTRAST);
  const distance = (option: { fill: Rgb }) => Math.abs(relativeLuminance(option.fill) - relativeLuminance(base));
  const { on, fill: chosen } = (standsOut.length > 0 ? standsOut : options).reduce((best, option) =>
    distance(option) < distance(best) ? option : best,
  );
  const fill = snap(chosen);

  // Hover and active move away from the label colour, so the label's contrast can only grow.
  const away = on === WHITE ? BLACK : WHITE;
  const subtle = snap(mix(textSurface, fill, SUBTLE_TINT));
  const text = ensureContrast(ensureContrast(fill, textSurface, MIN_TEXT_CONTRAST + MARGIN), subtle, MIN_TEXT_CONTRAST + MARGIN);

  return {
    fill: toHex(fill),
    hover: toHex(mix(fill, away, HOVER_SHIFT)),
    active: toHex(mix(fill, away, ACTIVE_SHIFT)),
    on: toHex(on),
    text: toHex(text),
  };
}
