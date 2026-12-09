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
