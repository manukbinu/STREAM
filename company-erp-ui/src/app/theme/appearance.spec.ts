import {
  APPEARANCE_VERSION,
  BAR_STYLES,
  CONTENT_WIDTHS,
  DEFAULT_APPEARANCE,
  DEPTH_LEVELS,
  FIELD_STYLES,
  FONT_FACES,
  FONT_FAMILIES,
  FONT_WEIGHTS,
  ICON_SCALES,
  NAVBAR_HEIGHTS,
  NAVBAR_POSITIONS,
  RADIUS_SCALES,
  SEED_VARIABLE_NAMES,
  SIDEBAR_POSITIONS,
  SIDEBAR_STATES,
  SURFACE_STYLES,
  TABLE_STYLES,
  choiceAttributes,
  normalizeSeed,
  parseAppearance,
  patchAppearance,
  sameAppearance,
  seedVariables,
  serializeAppearance,
  themeOf,
  type AppearanceSettings,
} from './appearance';
import { NO_SEEDS } from './palette';

describe('parseAppearance', () => {
  it.each([undefined, null, 'dark', 42, [], {}, { version: 2, mode: 'dark' }, { version: '1', mode: 'dark' }])(
    'falls back to the defaults for %j',
    (input) => {
      expect(parseAppearance(input)).toEqual(DEFAULT_APPEARANCE);
    },
  );

  it('reads a valid object, every setting of it', () => {
    const settings = parseAppearance({
      version: 1,
      mode: 'dark',
      density: 'compact',
      effects: 'reduced',
      depth: 'strong',
      textScale: 'large',
      fontFamily: 'inter',
      fontWeight: 'medium',
      seeds: { primary: '#0D9488', secondary: '#7c3aed', accent: '#FACC15', background: '#0a1a2f', text: '#e8eef7' },
      layout: { contentWidth: 'wide', radius: 'round', cardStyle: 'flat', buttonStyle: 'flat', tableStyle: 'striped', iconSize: 'large', fieldStyle: 'outlined' },
      navbar: { style: 'solid', height: 'tall', position: 'scrolling' },
      sidebar: { state: 'collapsed', position: 'end', style: 'solid' },
    });

    expect(settings).toEqual({
      version: 1,
      mode: 'dark',
      density: 'compact',
      effects: 'reduced',
      depth: 'strong',
      textScale: 'large',
      fontFamily: 'inter',
      fontWeight: 'medium',
      seeds: { primary: '#0d9488', secondary: '#7c3aed', accent: '#facc15', background: '#0a1a2f', text: '#e8eef7' },
      layout: { contentWidth: 'wide', radius: 'round', cardStyle: 'flat', buttonStyle: 'flat', tableStyle: 'striped', iconSize: 'large', fieldStyle: 'outlined' },
      navbar: { style: 'solid', height: 'tall', position: 'scrolling' },
      sidebar: { state: 'collapsed', position: 'end', style: 'solid' },
    });
  });

  it('replaces only the fields it does not understand', () => {
    const settings = parseAppearance({
      version: 1,
      mode: 'purple',
      density: 'compact',
      effects: 'glittery',
      depth: 'bottomless',
      fontFamily: 'comic-sans',
      seeds: { primary: 'not a colour', text: 'url(x)' },
      layout: { radius: 'round', cardStyle: 'glowing' },
      navbar: { height: 'giant' },
      sidebar: { state: 'floating', position: 'end' },
    });

    expect(settings).toEqual({
      ...DEFAULT_APPEARANCE,
      density: 'compact',
      layout: { ...DEFAULT_APPEARANCE.layout, radius: 'round' },
      sidebar: { ...DEFAULT_APPEARANCE.sidebar, position: 'end' },
    });
  });

  it('reads settings saved by an earlier release as what they were, with the defaults for what they never had', () => {
    const settings = parseAppearance({ version: 1, mode: 'dark', density: 'compact', effects: 'full', textScale: 'large', seeds: { primary: '#0d9488' } });

    expect(settings).toEqual({ ...DEFAULT_APPEARANCE, mode: 'dark', density: 'compact', textScale: 'large', seeds: { ...NO_SEEDS, primary: '#0d9488' } });
  });

  it.each(['huge', 3, null, '1.25'])('does not take %j for a text size', (textScale) => {
    expect(parseAppearance({ version: 1, textScale }).textScale).toBe('default');
  });

  it('ignores unknown keys, including the boot cache, and cannot be tricked into carrying them', () => {
    const settings = parseAppearance({ version: 1, mode: 'light', cache: { '--erp-seed-primary-light-fill': '#000000' }, family: 'dark', extra: 1 });

    expect(Object.keys(settings).sort()).toEqual(['density', 'depth', 'effects', 'fontFamily', 'fontWeight', 'layout', 'mode', 'navbar', 'seeds', 'sidebar', 'textScale', 'version']);
  });

  it.each([
    ['depth', DEPTH_LEVELS],
    ['fontFamily', FONT_FAMILIES],
    ['fontWeight', FONT_WEIGHTS],
  ] as const)('accepts every value of %s and no other', (key, values) => {
    for (const value of values) {
      expect(parseAppearance({ version: 1, [key]: value })[key]).toBe(value);
    }
    expect(parseAppearance({ version: 1, [key]: 'nope' })[key]).toBe(DEFAULT_APPEARANCE[key]);
  });

  it.each([
    ['layout', 'contentWidth', CONTENT_WIDTHS],
    ['layout', 'radius', RADIUS_SCALES],
    ['layout', 'cardStyle', SURFACE_STYLES],
    ['layout', 'buttonStyle', SURFACE_STYLES],
    ['layout', 'tableStyle', TABLE_STYLES],
    ['layout', 'iconSize', ICON_SCALES],
    ['layout', 'fieldStyle', FIELD_STYLES],
    ['navbar', 'style', BAR_STYLES],
    ['navbar', 'height', NAVBAR_HEIGHTS],
    ['navbar', 'position', NAVBAR_POSITIONS],
    ['sidebar', 'state', SIDEBAR_STATES],
    ['sidebar', 'position', SIDEBAR_POSITIONS],
    ['sidebar', 'style', BAR_STYLES],
  ] as const)('accepts every value of %s.%s and no other', (group, key, values) => {
    const read = (value: string) => (parseAppearance({ version: 1, [group]: { [key]: value } })[group] as unknown as Record<string, string>)[key];

    for (const value of values) {
      expect(read(value)).toBe(value);
    }
    expect(read('nope')).toBe((DEFAULT_APPEARANCE[group] as unknown as Record<string, string>)[key]);
  });

  it('accepts short hex colours and normalises them', () => {
    expect(normalizeSeed('#0A0')).toBe('#00aa00');
    expect(normalizeSeed('url(javascript:alert(1))')).toBeNull();
    expect(normalizeSeed(42)).toBeNull();
  });
});

describe('patchAppearance', () => {
  it('changes the settings it names, each group in part, and leaves the rest', () => {
    const next = patchAppearance(DEFAULT_APPEARANCE, { mode: 'dark', seeds: { text: '#222222' }, navbar: { height: 'tall' }, sidebar: { state: 'overlay' }, layout: { radius: 'sharp' } });

    expect(next).toEqual({
      ...DEFAULT_APPEARANCE,
      mode: 'dark',
      seeds: { ...NO_SEEDS, text: '#222222' },
      navbar: { ...DEFAULT_APPEARANCE.navbar, height: 'tall' },
      sidebar: { ...DEFAULT_APPEARANCE.sidebar, state: 'overlay' },
      layout: { ...DEFAULT_APPEARANCE.layout, radius: 'sharp' },
    });
    expect(DEFAULT_APPEARANCE.mode).toBe('system');
  });

  it('returns settings equal to the old ones when it names nothing', () => {
    expect(sameAppearance(patchAppearance(DEFAULT_APPEARANCE, {}), DEFAULT_APPEARANCE)).toBe(true);
  });
});

describe('sameAppearance', () => {
  it('is true for the same settings, however they were made, and false for any one setting that differs', () => {
    expect(sameAppearance(DEFAULT_APPEARANCE, parseAppearance({ version: 1 }))).toBe(true);

    const changes = [
      { mode: 'dark' },
      { density: 'compact' },
      { effects: 'off' },
      { depth: 'strong' },
      { textScale: 'large' },
      { fontFamily: 'inter' },
      { fontWeight: 'medium' },
      { seeds: { primary: '#0d9488' } },
      { seeds: { secondary: '#0d9488' } },
      { seeds: { accent: '#0d9488' } },
      { seeds: { background: '#ffffff' } },
      { seeds: { text: '#111111' } },
      { layout: { contentWidth: 'full' } },
      { layout: { radius: 'round' } },
      { layout: { cardStyle: 'flat' } },
      { layout: { buttonStyle: 'flat' } },
      { layout: { tableStyle: 'striped' } },
      { layout: { iconSize: 'small' } },
      { layout: { fieldStyle: 'outlined' } },
      { navbar: { style: 'solid' } },
      { navbar: { height: 'compact' } },
      { navbar: { position: 'scrolling' } },
      { sidebar: { state: 'collapsed' } },
      { sidebar: { position: 'end' } },
      { sidebar: { style: 'solid' } },
    ] as const;
    for (const change of changes) {
      expect(sameAppearance(DEFAULT_APPEARANCE, patchAppearance(DEFAULT_APPEARANCE, change)), JSON.stringify(change)).toBe(false);
    }
  });
});

describe('choiceAttributes', () => {
  it('has an attribute for every choice, and the attribute is what the choice is', () => {
    expect(choiceAttributes(DEFAULT_APPEARANCE)).toEqual({
      'data-density': 'comfortable',
      'data-effects': 'full',
      'data-depth': 'default',
      'data-font': 'system',
      'data-weight': 'regular',
      'data-radius': 'default',
      'data-icon-size': 'default',
      'data-content-width': 'default',
      'data-card-style': 'raised',
      'data-button-style': 'raised',
      'data-table-style': 'plain',
      'data-field-style': 'inset',
      'data-navbar-style': 'glass',
      'data-navbar-height': 'default',
      'data-navbar-position': 'fixed',
      'data-sidebar-state': 'expanded',
      'data-sidebar-position': 'start',
      'data-sidebar-style': 'glass',
    });
  });
});

describe('fonts', () => {
  it('has a stylesheet for every family but the system font, which needs none', () => {
    expect(FONT_FACES.system.stylesheet).toBeNull();
    for (const family of FONT_FAMILIES.filter((name) => name !== 'system')) {
      expect(FONT_FACES[family].stylesheet, family).toBe(`font-${family}.css`);
      expect(FONT_FACES[family].face, family).toMatch(/ Variable$/);
    }
  });
});

describe('themeOf', () => {
  it('is the mode, with system following the operating system', () => {
    expect(themeOf({ ...DEFAULT_APPEARANCE, mode: 'light' }, true)).toBe('light');
    expect(themeOf({ ...DEFAULT_APPEARANCE, mode: 'dark' }, false)).toBe('dark');
    expect(themeOf({ ...DEFAULT_APPEARANCE, mode: 'system' }, true)).toBe('dark');
    expect(themeOf({ ...DEFAULT_APPEARANCE, mode: 'system' }, false)).toBe('light');
  });

  it('is the lightness of a page background the person chose, whatever the mode says', () => {
    const dark = patchAppearance(DEFAULT_APPEARANCE, { mode: 'light', seeds: { background: '#0a1a2f' } });
    const light = patchAppearance(DEFAULT_APPEARANCE, { mode: 'dark', seeds: { background: '#fffbe6' } });

    expect(themeOf(dark, false)).toBe('dark');
    expect(themeOf(light, true)).toBe('light');
  });
});

describe('seedVariables', () => {
  it('is empty without a colour', () => {
    expect(seedVariables(NO_SEEDS)).toEqual({});
  });

  it('holds five tones for each theme of a brand colour, all plain #rrggbb', () => {
    const variables = seedVariables({ ...NO_SEEDS, primary: '#0d9488' });
    const names = SEED_VARIABLE_NAMES.filter((name) => name.startsWith('--erp-seed-primary-'));

    expect(Object.keys(variables).sort()).toEqual([...names].sort());
    expect(names).toHaveLength(10);
    for (const value of Object.values(variables)) {
      expect(value).toMatch(/^#[0-9a-f]{6}$/);
    }
  });

  it('derives the light and the dark tones separately', () => {
    const variables = seedVariables({ ...NO_SEEDS, primary: '#2563eb' });

    expect(variables['--erp-seed-primary-light-fill']).toBe('#2563eb');
    expect(variables['--erp-seed-primary-dark-fill']).not.toBe(variables['--erp-seed-primary-light-fill']);
  });

  it('knows every name it can write, once', () => {
    expect(new Set(SEED_VARIABLE_NAMES).size).toBe(SEED_VARIABLE_NAMES.length);
    for (const name of SEED_VARIABLE_NAMES) {
      expect(name).toMatch(/^--erp-seed-[a-z-]+$/);
    }
  });
});

describe('serializeAppearance', () => {
  it('round-trips through parseAppearance', () => {
    const settings: AppearanceSettings = {
      version: APPEARANCE_VERSION,
      mode: 'dark',
      density: 'compact',
      effects: 'off',
      depth: 'subtle',
      textScale: 'larger',
      fontFamily: 'noto-sans',
      fontWeight: 'medium',
      seeds: { ...NO_SEEDS, primary: '#7c3aed', background: '#0a1a2f' },
      layout: { contentWidth: 'full', radius: 'sharp', cardStyle: 'flat', buttonStyle: 'flat', tableStyle: 'striped', iconSize: 'small', fieldStyle: 'outlined' },
      navbar: { style: 'solid', height: 'compact', position: 'scrolling' },
      sidebar: { state: 'overlay', position: 'end', style: 'solid' },
    };

    expect(parseAppearance(JSON.parse(serializeAppearance(settings)))).toEqual(settings);
  });

  it('stores the derived tones for the boot script, and nothing when no colour is chosen', () => {
    const withBrand = JSON.parse(serializeAppearance({ ...DEFAULT_APPEARANCE, seeds: { ...NO_SEEDS, primary: '#7c3aed' } })) as { cache: object; family: unknown };
    const without = JSON.parse(serializeAppearance(DEFAULT_APPEARANCE)) as { cache: object; family: unknown };

    expect(Object.keys(withBrand.cache)).toHaveLength(10);
    expect(withBrand.family).toBeNull();
    expect(without.cache).toEqual({});
    expect(without.family).toBeNull();
  });

  it('says which theme a page background of the person\'s own belongs to, for the boot script', () => {
    const family = (background: string) => (JSON.parse(serializeAppearance({ ...DEFAULT_APPEARANCE, seeds: { ...NO_SEEDS, background } })) as { family: string }).family;

    expect(family('#fffbe6')).toBe('light');
    expect(family('#0a1a2f')).toBe('dark');
  });
});
