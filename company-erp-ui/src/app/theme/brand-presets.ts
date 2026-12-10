/** A curated brand colour: the whole interface (buttons, links, focus, selected states) follows it, in light and dark. */
export interface BrandPreset {
  readonly id: string;
  readonly name: string;
  /** `#rrggbb`. The engine moves it only as far as needed to stay readable, so any value here is safe. */
  readonly seed: string;
}

/** The first preset is the built-in brand: choosing it looks the same as having chosen nothing. */
export const BRAND_PRESETS: readonly BrandPreset[] = [
  { id: 'blue', name: 'Blue', seed: '#2563eb' },
  { id: 'teal', name: 'Teal', seed: '#0d9488' },
  { id: 'violet', name: 'Violet', seed: '#7c3aed' },
  { id: 'rose', name: 'Rose', seed: '#e11d48' },
  { id: 'amber', name: 'Amber', seed: '#d97706' },
  { id: 'slate', name: 'Slate', seed: '#475569' },
];

/**
 * Curated page backgrounds for the colour picker: a few paper-like lights and a few deep darks. A background of the person's own decides whether the
 * page is light or dark, so each of these says which (the picker shows only the colour; the name is for the list).
 */
export const BACKGROUND_PRESETS: readonly BrandPreset[] = [
  { id: 'paper', name: 'Paper', seed: '#f4efe6' },
  { id: 'snow', name: 'Snow', seed: '#f8fafc' },
  { id: 'mist', name: 'Mist', seed: '#e8edf5' },
  { id: 'sage', name: 'Sage', seed: '#e8f0e6' },
  { id: 'slate', name: 'Slate', seed: '#1f2937' },
  { id: 'navy', name: 'Navy', seed: '#0f1626' },
  { id: 'forest', name: 'Forest', seed: '#0f2a22' },
  { id: 'ink', name: 'Ink', seed: '#111111' },
];

/** Curated text colours for the colour picker: dark inks for a light page and light papers for a dark one. */
export const TEXT_PRESETS: readonly BrandPreset[] = [
  { id: 'ink', name: 'Ink', seed: '#111827' },
  { id: 'graphite', name: 'Graphite', seed: '#27272a' },
  { id: 'navy', name: 'Navy ink', seed: '#131b2c' },
  { id: 'brown', name: 'Brown', seed: '#3a2a10' },
  { id: 'white', name: 'White', seed: '#ffffff' },
  { id: 'cloud', name: 'Cloud', seed: '#e8eef7' },
  { id: 'cream', name: 'Cream', seed: '#fdf6e3' },
];
