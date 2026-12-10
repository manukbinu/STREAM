// The little colour maths of the colour picker: reading what a person types as a colour, and the WCAG contrast of two colours.
//
// This is pure (erasable TypeScript, no imports, no DOM) and it is a second copy of the maths in src/app/theme/color.ts, on purpose: the shared library knows
// nothing of the application, the theme engine included (docs/adr/0009). tools/color-picker-math.test.mjs runs both on a grid of colours and fails if they
// ever disagree, so the picker's "4.8:1 passes AA" and the engine's contrast guard can never say different things.

interface Channels {
  readonly r: number;
  readonly g: number;
  readonly b: number;
}

/** What is typed in a hex field, as a colour: six digits, with or without the `#`, in either case; `#rrggbb` in lower case, or `null`. */
export function completeHex(text: string): string | null {
  const match = /^#?([0-9a-f]{6})$/i.exec(text.trim());
  return match === null ? null : `#${match[1].toLowerCase()}`;
}

/** The short form (`#abc`, `abc`) written out (`#aabbcc`), or `null`. */
export function shortHex(text: string): string | null {
  const match = /^#?([0-9a-f])([0-9a-f])([0-9a-f])$/i.exec(text.trim());
  return match === null ? null : `#${match[1]}${match[1]}${match[2]}${match[2]}${match[3]}${match[3]}`.toLowerCase();
}

/** A colour as `#rrggbb` in lower case, if it is one (in either form), else `null`. Anything else (a name, a function, nothing) is not a colour. */
export function normalizeHex(value: unknown): string | null {
  return typeof value === 'string' ? (completeHex(value) ?? shortHex(value)) : null;
}

function channels(hex: string): Channels | null {
  const full = completeHex(hex);
  return full === null ? null : { r: Number.parseInt(full.slice(1, 3), 16), g: Number.parseInt(full.slice(3, 5), 16), b: Number.parseInt(full.slice(5, 7), 16) };
}

function linear(channel: number): number {
  const value = channel / 255;
  return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
}

function luminance(color: Channels): number {
  return 0.2126 * linear(color.r) + 0.7152 * linear(color.g) + 0.0722 * linear(color.b);
}

/** The WCAG contrast ratio of two `#rrggbb` colours (1 to 21, the same whichever way round), or `null` if either is not a colour. */
export function contrastBetween(foreground: string, background: string): number | null {
  const a = channels(foreground);
  const b = channels(background);
  if (a === null || b === null) {
    return null;
  }

  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (light + 0.05) / (dark + 0.05);
}

/** A number cut, never rounded up, to `decimals` places: 4.496 is 4.4 at one place, and does not read as the 4.5 that would pass. */
export function floorTo(value: number, decimals: number): number {
  const factor = 10 ** decimals;
  return Math.floor(value * factor + 1e-9) / factor;
}
