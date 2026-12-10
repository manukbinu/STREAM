import { PREFERENCE_KEYS, type PreferenceKey } from '@erp/core';
import {
  BAR_STYLES,
  CONTENT_WIDTHS,
  DENSITIES,
  DEPTH_LEVELS,
  EFFECT_LEVELS,
  FIELD_STYLES,
  FONT_FACES,
  FONT_FAMILIES,
  FONT_WEIGHTS,
  ICON_SCALES,
  NAVBAR_HEIGHTS,
  NAVBAR_POSITIONS,
  RADIUS_SCALES,
  SIDEBAR_POSITIONS,
  SIDEBAR_STATES,
  SURFACE_STYLES,
  TABLE_STYLES,
  TEXT_SCALES,
  THEME_MODES,
} from '@erp/theme';
import { SETTINGS, SETTINGS_GROUPS, SETTINGS_PAGES, THEME_KEYS, fontStack, settingOf, settingsOf } from './appearance-settings';

/** What the engine says each setting can be: the lists the server's registry agrees with. */
const ALLOWED: Readonly<Record<string, readonly string[]>> = {
  'appearance.mode': THEME_MODES,
  'appearance.density': DENSITIES,
  'appearance.effects': EFFECT_LEVELS,
  'appearance.depth': DEPTH_LEVELS,
  'typography.family': FONT_FAMILIES,
  'typography.scale': TEXT_SCALES,
  'typography.weight': FONT_WEIGHTS,
  'navbar.style': BAR_STYLES,
  'navbar.height': NAVBAR_HEIGHTS,
  'navbar.position': NAVBAR_POSITIONS,
  'sidebar.state': SIDEBAR_STATES,
  'sidebar.position': SIDEBAR_POSITIONS,
  'sidebar.style': BAR_STYLES,
  'layout.contentWidth': CONTENT_WIDTHS,
  'layout.radius': RADIUS_SCALES,
  'layout.cardStyle': SURFACE_STYLES,
  'layout.buttonStyle': SURFACE_STYLES,
  'layout.tableStyle': TABLE_STYLES,
  'layout.iconSize': ICON_SCALES,
  'layout.fieldStyle': FIELD_STYLES,
};

const COLOURS: readonly PreferenceKey[] = ['appearance.primary', 'appearance.secondary', 'appearance.accent', 'appearance.background', 'appearance.text'];

describe('the settings the screens know', () => {
  it('are every setting of the registry, once each', () => {
    const keys = SETTINGS.map((setting) => setting.key);

    expect(new Set(keys).size).toBe(keys.length);
    expect([...keys].sort()).toEqual([...PREFERENCE_KEYS].sort());
  });

  it.each(Object.keys(ALLOWED))('offer %s exactly the choices the engine allows, in its order', (key) => {
    const setting = settingOf(key as PreferenceKey);

    expect(setting.kind === 'colour' ? [] : setting.options.map((option) => option.value)).toEqual([...ALLOWED[key]]);
  });

  it('have the five colours as colours, each for the colour the engine calls it', () => {
    for (const key of COLOURS) {
      const setting = settingOf(key);
      expect(setting.kind).toBe('colour');
      expect(setting.kind === 'colour' ? `appearance.${setting.role}` : '').toBe(key);
    }
    expect(SETTINGS.filter((setting) => setting.kind === 'colour')).toHaveLength(5);
  });

  it('give a colour presets that are colours, and a built-in colour only where the interface has one', () => {
    for (const key of COLOURS) {
      const setting = settingOf(key);
      if (setting.kind !== 'colour') {
        throw new Error('not a colour');
      }
      expect(setting.presets.length).toBeGreaterThan(0);
      expect(setting.presets.every((preset) => /^#[0-9a-f]{6}$/i.test(preset.value))).toBe(true);
      expect(setting.builtIn === null).toBe(key === 'appearance.background' || key === 'appearance.text');
    }
  });

  it('say what each choice is in words, none twice for the same setting, and what the setting does', () => {
    for (const setting of SETTINGS) {
      expect(setting.label.length).toBeGreaterThan(0);
      expect(setting.help.length).toBeGreaterThan(10);
      if (setting.kind !== 'colour') {
        const labels = setting.options.map((option) => option.label);
        expect(new Set(labels).size).toBe(labels.length);
        expect(labels.every((label) => label.length > 0)).toBe(true);
      }
    }
  });

  it('can be locked, except the two the server never lets an organization lock: the text size and the effects level', () => {
    expect(SETTINGS.filter((setting) => !setting.lockable).map((setting) => setting.key)).toEqual(['appearance.effects', 'typography.scale']);
  });

  it('show each typeface in its own face, and the system font in the interface\'s own stack', () => {
    const family = settingOf('typography.family');
    expect(family.kind).toBe('font');
    if (family.kind !== 'font') {
      return;
    }

    expect(family.options.map((option) => option.label)).toEqual(FONT_FAMILIES.map((id) => FONT_FACES[id].name));
    expect(fontStack('system')).toBe('var(--erp-font-family-system)');
    expect(fontStack('inter')).toBe("'Inter Variable', var(--erp-font-family-system)");
    expect(family.options.every((option) => option.fontFamily !== undefined && option.fontFamily.endsWith('var(--erp-font-family-system)'))).toBe(true);
  });

  it('are found by key, and a key that does not exist is a fault', () => {
    expect(settingOf('layout.radius').label).toBe('Corners');
    expect(settingsOf(['navbar.style', 'navbar.height']).map((setting) => setting.key)).toEqual(['navbar.style', 'navbar.height']);
    expect(() => settingOf('layout.sparkle' as PreferenceKey)).toThrow('layout.sparkle');
  });
});

describe('the screens and the groups', () => {
  it('hold every setting once between the five personal screens', () => {
    const keys = Object.values(SETTINGS_PAGES).flatMap((page) => page.keys);

    expect(new Set(keys).size).toBe(keys.length);
    expect([...keys].sort()).toEqual([...PREFERENCE_KEYS].sort());
  });

  it('hold every setting once between the groups of the organization\'s screen, in the order of the menus', () => {
    const keys = SETTINGS_GROUPS.flatMap((group) => group.keys);

    expect([...keys].sort()).toEqual([...PREFERENCE_KEYS].sort());
    expect(SETTINGS_GROUPS.map((group) => group.id)).toEqual(['theme', 'colours', 'typography', 'navbar', 'sidebar', 'layout']);
  });

  it('say the theme may hold the colour theme, the depth, the effects and the five colours, and nothing else', () => {
    expect([...THEME_KEYS].sort()).toEqual(['appearance.accent', 'appearance.background', 'appearance.depth', 'appearance.effects', 'appearance.mode', 'appearance.primary', 'appearance.secondary', 'appearance.text']);
  });
});
