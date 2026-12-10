import { contrastRatio, parseHex, toHex, type Rgb } from './color';
import {
  BUILT_IN_SEEDS,
  DEFAULT_SURFACES,
  DEFAULT_TEXT,
  HUES,
  NO_SEEDS,
  SEED_VARIABLE_NAMES,
  familyOf,
  glassWorst,
  paletteVariables,
  resolvePalette,
  textSurfaces,
} from './palette';

const rgb = (hex: string) => parseHex(hex) as Rgb;

describe('resolvePalette', () => {
  it('is the built-in surfaces and text where nothing is chosen, for each theme', () => {
    for (const theme of ['light', 'dark'] as const) {
      const palette = resolvePalette(NO_SEEDS, theme);

      expect(palette.theme).toBe(theme);
      expect(palette.custom).toBe(false);
      expect(palette.surfaces).toBe(DEFAULT_SURFACES[theme]);
      expect(palette.text).toBe(DEFAULT_TEXT[theme]);
      expect(palette.shade).toBeNull();
      expect(palette.glass).toBeNull();
      expect(palette.glow).toEqual({ secondary: null, accent: null });
    }
  });

  it('gives a page of the person\'s own glass of its own, light or dark, so that a region of the other theme inside it reads as the page does', () => {
    const light = resolvePalette({ ...NO_SEEDS, background: '#fffbe6' }, 'light');
    const dark = resolvePalette({ ...NO_SEEDS, background: '#0a1a2f' }, 'light');

    expect(toHex(light.glass as Rgb)).toBe('#ffffff');
    expect(light.theme).toBe('light');
    expect(dark.theme).toBe('dark');
    expect(toHex(dark.glass as Rgb)).toMatch(/^#[0-9a-f]{6}$/);
    expect(toHex(dark.glass as Rgb)).not.toBe('#ffffff');
  });

  it('has tones for every hue, and a built-in seed for each', () => {
    const palette = resolvePalette(NO_SEEDS, 'light');

    expect(HUES).toEqual(['primary', 'secondary', 'accent', 'success', 'warning', 'danger', 'info']);
    for (const hue of HUES) {
      expect(BUILT_IN_SEEDS[hue]).toMatch(/^#[0-9a-f]{6}$/);
      expect(palette.hues[hue].fill).toMatch(/^#[0-9a-f]{6}$/);
    }
    expect(palette.hues.primary.fill).toBe('#2563eb');
  });

  it('puts the colour a person chose in place of the built-in one, for both themes', () => {
    for (const theme of ['light', 'dark'] as const) {
      expect(resolvePalette({ ...NO_SEEDS, primary: '#7c3aed' }, theme).hues.primary.fill).not.toBe(resolvePalette(NO_SEEDS, theme).hues.primary.fill);
    }
    expect(resolvePalette({ ...NO_SEEDS, secondary: '#e11d48' }, 'light').hues.secondary.fill).toBe('#e11d48');
  });

  it('makes a page the person\'s own, and derives every surface and text from it so that it reads', () => {
    for (const background of ['#fffbe6', '#d9e2ec', '#0a1a2f', '#000000']) {
      const palette = resolvePalette({ ...NO_SEEDS, background }, 'light');

      expect(palette.custom).toBe(true);
      expect(toHex(palette.surfaces.bg)).toBe(background);
      for (const surface of textSurfaces(palette.surfaces)) {
        expect(contrastRatio(palette.text.text, surface)).toBeGreaterThanOrEqual(4.5);
        expect(contrastRatio(palette.text.muted, surface)).toBeGreaterThanOrEqual(4.5);
        expect(contrastRatio(palette.borderStrong, surface)).toBeGreaterThanOrEqual(3);
      }
    }
  });

  it('is the same page in both themes: a background of the person\'s own is one theme', () => {
    const seeds = { ...NO_SEEDS, background: '#0a1a2f', text: '#e8eef7' };

    expect(resolvePalette(seeds, 'light')).toEqual(resolvePalette(seeds, 'dark'));
    expect(resolvePalette(seeds, 'light').theme).toBe('dark');
  });

  it('keeps the text colour exactly as chosen', () => {
    const palette = resolvePalette({ ...NO_SEEDS, background: '#fffbe6', text: '#3a2a10' }, 'dark');

    expect(toHex(palette.text.text)).toBe('#3a2a10');
  });

  it('derives the surfaces in the order the built-in ones have: raised and flat are lighter than the page on a light one, and the wells darker', () => {
    const light = resolvePalette({ ...NO_SEEDS, background: '#d9e2ec' }, 'light').surfaces;
    const dark = resolvePalette({ ...NO_SEEDS, background: '#0a1a2f' }, 'light').surfaces;
    const luminance = (color: Rgb) => contrastRatio(color, rgb('#000000'));

    expect(luminance(light.surface)).toBeGreaterThan(luminance(light.raised));
    expect(luminance(light.raised)).toBeGreaterThan(luminance(light.bg));
    expect(luminance(light.sunken)).toBeLessThan(luminance(light.bg));
    expect(luminance(dark.raised)).toBeGreaterThan(luminance(dark.surface));
    expect(luminance(dark.surface)).toBeGreaterThan(luminance(dark.bg));
    expect(luminance(dark.sunken)).toBeLessThan(luminance(dark.bg));
  });

  it('softens the glow of a secondary or an accent colour towards the page, so that a black or white one cannot darken the glass', () => {
    const palette = resolvePalette({ ...NO_SEEDS, secondary: '#000000', accent: '#ffffff' }, 'light');

    expect(palette.glow.secondary).not.toBeNull();
    expect(contrastRatio(palette.glow.secondary as Rgb, palette.surfaces.bg)).toBeLessThan(contrastRatio(rgb(palette.hues.secondary.fill), palette.surfaces.bg));
  });

  it('measures the glass at its worst: darker than the page on a light one, lighter on a dark one', () => {
    const light = DEFAULT_SURFACES.light;
    const dark = DEFAULT_SURFACES.dark;

    expect(contrastRatio(light.glass, rgb('#000000'))).toBeLessThan(contrastRatio(light.bg, rgb('#000000')));
    expect(contrastRatio(dark.glass, rgb('#ffffff'))).toBeLessThan(contrastRatio(dark.bg, rgb('#ffffff')));
    expect(toHex(glassWorst('light', rgb('#ffffff'), rgb('#ffffff')))).toMatch(/^#[0-9a-f]{6}$/);
  });
});

describe('familyOf', () => {
  it('is the theme a page background belongs to: the one whose text reads on it', () => {
    expect(familyOf({ ...NO_SEEDS, background: '#fffbe6' })).toBe('light');
    expect(familyOf({ ...NO_SEEDS, background: '#0a1a2f' })).toBe('dark');
    expect(familyOf({ ...NO_SEEDS, background: '#ffffff' })).toBe('light');
    expect(familyOf({ ...NO_SEEDS, background: '#000000' })).toBe('dark');
    expect(familyOf(NO_SEEDS)).toBeNull();
    expect(familyOf({ ...NO_SEEDS, primary: '#7c3aed' })).toBeNull();
  });
});

describe('paletteVariables', () => {
  it('writes nothing when no colour is chosen', () => {
    expect(paletteVariables(NO_SEEDS)).toEqual({});
  });

  it('writes only names it knows, and only colours or r g b', () => {
    const variables = paletteVariables({ primary: '#7c3aed', secondary: '#0d9488', accent: '#facc15', background: '#0a1a2f', text: '#e8eef7' });

    expect(Object.keys(variables).length).toBeGreaterThan(80);
    for (const [name, value] of Object.entries(variables)) {
      expect(SEED_VARIABLE_NAMES).toContain(name);
      expect(value).toMatch(/^(#[0-9a-f]{6}|\d{1,3} \d{1,3} \d{1,3})$/);
    }
  });

  it('writes the tones of the colours that were chosen, and of those alone, when the page is the built-in one', () => {
    const names = Object.keys(paletteVariables({ ...NO_SEEDS, accent: '#facc15' }));

    expect(names.sort()).toEqual(
      [...SEED_VARIABLE_NAMES.filter((name) => name.startsWith('--erp-seed-accent-')), '--erp-seed-glow-accent-light', '--erp-seed-glow-accent-dark'].sort(),
    );
  });
});
