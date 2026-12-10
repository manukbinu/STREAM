/** A colour to choose without typing it: a name for people who cannot tell it by sight, and the colour as `#rrggbb`. */
export interface ColorPreset {
  readonly name: string;
  readonly value: string;
}

/**
 * The colours the picker offers when it is not given others: strong, clear hues of the kind a brand is made of. They are safe to choose, because the theme
 * engine never uses a colour as it is chosen: it moves it only as far as needed to read (docs/adr/0013), so a pale yellow becomes a deeper yellow.
 */
export const COLOR_PRESETS: readonly ColorPreset[] = [
  { name: 'Blue', value: '#2563eb' },
  { name: 'Indigo', value: '#4f46e5' },
  { name: 'Violet', value: '#7c3aed' },
  { name: 'Pink', value: '#db2777' },
  { name: 'Rose', value: '#e11d48' },
  { name: 'Orange', value: '#ea580c' },
  { name: 'Amber', value: '#d97706' },
  { name: 'Green', value: '#15803d' },
  { name: 'Teal', value: '#0d9488' },
  { name: 'Cyan', value: '#0e7490' },
  { name: 'Navy', value: '#1e3a8a' },
  { name: 'Slate', value: '#475569' },
];
