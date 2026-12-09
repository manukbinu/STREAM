import {
  APPEARANCE_VERSION,
  DEFAULT_APPEARANCE,
  SEED_VARIABLE_NAMES,
  normalizeSeed,
  parseAppearance,
  seedVariables,
  serializeAppearance,
  type AppearanceSettings,
} from './appearance';

describe('parseAppearance', () => {
  it.each([undefined, null, 'dark', 42, [], {}, { version: 2, mode: 'dark' }, { version: '1', mode: 'dark' }])(
    'falls back to the defaults for %j',
    (input) => {
      expect(parseAppearance(input)).toEqual(DEFAULT_APPEARANCE);
    },
  );

  it('reads a valid object', () => {
    const settings = parseAppearance({ version: 1, mode: 'dark', density: 'compact', effects: 'reduced', textScale: 'large', seeds: { primary: '#0D9488' } });

    expect(settings).toEqual({ version: 1, mode: 'dark', density: 'compact', effects: 'reduced', textScale: 'large', seeds: { primary: '#0d9488' } });
  });

  it('replaces only the fields it does not understand', () => {
    const settings = parseAppearance({ version: 1, mode: 'purple', density: 'compact', effects: 'glittery', seeds: { primary: 'not a colour' } });

    expect(settings).toEqual({
      version: 1,
      mode: DEFAULT_APPEARANCE.mode,
      density: 'compact',
      effects: DEFAULT_APPEARANCE.effects,
      textScale: DEFAULT_APPEARANCE.textScale,
      seeds: { primary: null },
    });
  });

  it('reads settings saved before the text size existed as the default size', () => {
    expect(parseAppearance({ version: 1, mode: 'dark', density: 'compact', effects: 'full', seeds: { primary: null } }).textScale).toBe('default');
  });

  it.each(['huge', 3, null, '1.25'])('does not take %j for a text size', (textScale) => {
    expect(parseAppearance({ version: 1, textScale }).textScale).toBe('default');
  });

  it('reads settings saved before the effects level existed as the full effects', () => {
    expect(parseAppearance({ version: 1, mode: 'dark', density: 'compact', seeds: { primary: null } }).effects).toBe('full');
  });

  it('ignores unknown keys, including the boot cache, and cannot be tricked into carrying them', () => {
    const settings = parseAppearance({ version: 1, mode: 'light', cache: { '--erp-seed-primary-light-fill': '#000000' }, extra: 1 });

    expect(Object.keys(settings).sort()).toEqual(['density', 'effects', 'mode', 'seeds', 'textScale', 'version']);
  });

  it('accepts short hex colours and normalises them', () => {
    expect(normalizeSeed('#0A0')).toBe('#00aa00');
    expect(normalizeSeed('url(javascript:alert(1))')).toBeNull();
    expect(normalizeSeed(42)).toBeNull();
  });
});

describe('seedVariables', () => {
  it('is empty without a brand colour', () => {
    expect(seedVariables({ primary: null })).toEqual({});
  });

  it('holds five tones for each theme, all plain #rrggbb', () => {
    const variables = seedVariables({ primary: '#0d9488' });

    expect(Object.keys(variables).sort()).toEqual([...SEED_VARIABLE_NAMES].sort());
    expect(SEED_VARIABLE_NAMES).toHaveLength(10);
    expect(new Set(SEED_VARIABLE_NAMES).size).toBe(10);
    for (const value of Object.values(variables)) {
      expect(value).toMatch(/^#[0-9a-f]{6}$/);
    }
  });

  it('derives the light and the dark tones separately', () => {
    const variables = seedVariables({ primary: '#2563eb' });

    expect(variables['--erp-seed-primary-light-fill']).toBe('#2563eb');
    expect(variables['--erp-seed-primary-dark-fill']).not.toBe(variables['--erp-seed-primary-light-fill']);
  });
});

describe('serializeAppearance', () => {
  it('round-trips through parseAppearance', () => {
    const settings: AppearanceSettings = { version: APPEARANCE_VERSION, mode: 'dark', density: 'compact', effects: 'off', textScale: 'larger', seeds: { primary: '#7c3aed' } };

    expect(parseAppearance(JSON.parse(serializeAppearance(settings)))).toEqual(settings);
  });

  it('stores the derived tones for the boot script, and nothing when there is no brand colour', () => {
    const withBrand = JSON.parse(serializeAppearance({ ...DEFAULT_APPEARANCE, seeds: { primary: '#7c3aed' } })) as { cache: object };
    const without = JSON.parse(serializeAppearance(DEFAULT_APPEARANCE)) as { cache: object };

    expect(Object.keys(withBrand.cache)).toHaveLength(10);
    expect(without.cache).toEqual({});
  });
});
