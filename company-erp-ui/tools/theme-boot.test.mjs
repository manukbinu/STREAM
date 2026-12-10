// public/theme-boot.js runs before Angular and before the first paint. It cannot import anything, so its copy of the contract
// (storage key, attribute names, the values of every choice, the names of the custom properties, stored shape) is checked here against the
// real engine code in src/app/theme/: the boot script is fed exactly what the engine writes, and must set exactly what the engine would.

import './ts-hooks.mjs';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import vm from 'node:vm';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const appearance = await import('../src/app/theme/appearance.ts');
const palette = await import('../src/app/theme/palette.ts');
const {
  APPEARANCE_STORAGE_KEY,
  BAR_STYLES,
  CONTENT_WIDTHS,
  DEFAULT_APPEARANCE,
  DEPTH_LEVELS,
  DENSITY_ATTRIBUTE,
  DENSITIES,
  EFFECTS_ATTRIBUTE,
  EFFECT_LEVELS,
  FIELD_STYLES,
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
  TEXT_SCALE_VALUES,
  TEXT_SCALE_VARIABLE,
  THEME_ATTRIBUTE,
  choiceAttributes,
  patchAppearance,
  serializeAppearance,
} = appearance;
const { NO_SEEDS, SEED_VARIABLE_NAMES } = palette;

const script = readFileSync(join(root, 'public/theme-boot.js'), 'utf8');

/** Runs the boot script against a fake page and returns what it did to <html>. */
function boot({ stored, systemDark = false, storageThrows = false, matchMediaThrows = false }) {
  const attributes = {};
  const variables = {};
  const documentElement = {
    setAttribute: (name, value) => (attributes[name] = value),
    style: { setProperty: (name, value) => (variables[name] = value) },
  };
  const localStorage = {
    getItem: (key) => {
      if (storageThrows) {
        throw new Error('storage is blocked');
      }
      return key === APPEARANCE_STORAGE_KEY ? (stored ?? null) : null;
    },
  };
  const matchMedia = (query) => {
    if (matchMediaThrows) {
      throw new Error('no matchMedia');
    }
    return { matches: query === '(prefers-color-scheme: dark)' && systemDark };
  };

  vm.runInNewContext(script, { document: { documentElement }, window: { localStorage, matchMedia } });
  return { attributes, variables };
}

const saved = (patch) => serializeAppearance({ ...DEFAULT_APPEARANCE, ...patch });
const seeded = (seeds, patch = {}) => serializeAppearance(patchAppearance(DEFAULT_APPEARANCE, { ...patch, seeds: { ...NO_SEEDS, ...seeds } }));

test('nothing saved: light, whatever the operating system says', () => {
  assert.equal(boot({ systemDark: false }).attributes[THEME_ATTRIBUTE], 'light');
  assert.equal(boot({ systemDark: true }).attributes[THEME_ATTRIBUTE], 'light');
  assert.equal(boot({}).attributes[DENSITY_ATTRIBUTE], 'comfortable');
});

test('an explicit mode beats the operating system', () => {
  assert.equal(boot({ stored: saved({ mode: 'dark' }), systemDark: false }).attributes[THEME_ATTRIBUTE], 'dark');
  assert.equal(boot({ stored: saved({ mode: 'light' }), systemDark: true }).attributes[THEME_ATTRIBUTE], 'light');
  assert.equal(boot({ stored: saved({ mode: 'system' }), systemDark: true }).attributes[THEME_ATTRIBUTE], 'dark');
});

test('the saved density is applied', () => {
  assert.equal(boot({ stored: saved({ density: 'compact' }) }).attributes[DENSITY_ATTRIBUTE], 'compact');
  assert.equal(boot({ stored: saved({ density: 'comfortable' }) }).attributes[DENSITY_ATTRIBUTE], 'comfortable');
});

test('the saved effects level is applied, and anything else is the full effects', () => {
  assert.equal(boot({}).attributes[EFFECTS_ATTRIBUTE], 'full');
  assert.equal(boot({ stored: saved({ effects: 'reduced' }) }).attributes[EFFECTS_ATTRIBUTE], 'reduced');
  assert.equal(boot({ stored: saved({ effects: 'off' }) }).attributes[EFFECTS_ATTRIBUTE], 'off');
  assert.equal(boot({ stored: saved({ effects: 'glittery' }) }).attributes[EFFECTS_ATTRIBUTE], 'full');
});

test('the saved text size is applied as the engine would apply it, and the default adds nothing', () => {
  for (const scale of TEXT_SCALES) {
    const { variables } = boot({ stored: saved({ textScale: scale }) });

    if (scale === 'default') {
      assert.equal(variables[TEXT_SCALE_VARIABLE], undefined);
    } else {
      assert.equal(Number(variables[TEXT_SCALE_VARIABLE]), TEXT_SCALE_VALUES[scale], scale);
    }
  }
});

test('a text size it does not know, or one that is not text, changes nothing', () => {
  for (const textScale of ['huge', 3, null, '1.25', '9999px']) {
    const stored = JSON.stringify({ ...DEFAULT_APPEARANCE, textScale });

    assert.deepEqual(boot({ stored }).variables, {}, String(textScale));
  }
});

test('settings saved before the text size existed still apply', () => {
  const { textScale: _ignored, ...older } = DEFAULT_APPEARANCE;
  const { attributes, variables } = boot({ stored: JSON.stringify({ ...older, mode: 'dark' }) });

  assert.equal(attributes[THEME_ATTRIBUTE], 'dark');
  assert.deepEqual(variables, {});
});

// --- every choice ---------------------------------------------------------------------------------------------------------------

const CHOICES = [
  ['density', DENSITIES, (value) => ({ density: value })],
  ['effects', EFFECT_LEVELS, (value) => ({ effects: value })],
  ['depth', DEPTH_LEVELS, (value) => ({ depth: value })],
  ['fontFamily', FONT_FAMILIES, (value) => ({ fontFamily: value })],
  ['fontWeight', FONT_WEIGHTS, (value) => ({ fontWeight: value })],
  ['layout.contentWidth', CONTENT_WIDTHS, (value) => ({ layout: { contentWidth: value } })],
  ['layout.radius', RADIUS_SCALES, (value) => ({ layout: { radius: value } })],
  ['layout.cardStyle', SURFACE_STYLES, (value) => ({ layout: { cardStyle: value } })],
  ['layout.buttonStyle', SURFACE_STYLES, (value) => ({ layout: { buttonStyle: value } })],
  ['layout.tableStyle', TABLE_STYLES, (value) => ({ layout: { tableStyle: value } })],
  ['layout.iconSize', ICON_SCALES, (value) => ({ layout: { iconSize: value } })],
  ['layout.fieldStyle', FIELD_STYLES, (value) => ({ layout: { fieldStyle: value } })],
  ['navbar.style', BAR_STYLES, (value) => ({ navbar: { style: value } })],
  ['navbar.height', NAVBAR_HEIGHTS, (value) => ({ navbar: { height: value } })],
  ['navbar.position', NAVBAR_POSITIONS, (value) => ({ navbar: { position: value } })],
  ['sidebar.state', SIDEBAR_STATES, (value) => ({ sidebar: { state: value } })],
  ['sidebar.position', SIDEBAR_POSITIONS, (value) => ({ sidebar: { position: value } })],
  ['sidebar.style', BAR_STYLES, (value) => ({ sidebar: { style: value } })],
];

for (const [name, values, patch] of CHOICES) {
  test(`every ${name} the engine has is applied to the page as the engine would apply it`, () => {
    for (const value of values) {
      const settings = patchAppearance(DEFAULT_APPEARANCE, patch(value));
      const { attributes } = boot({ stored: serializeAppearance(settings) });

      assert.deepEqual(
        Object.fromEntries(Object.entries(attributes).filter(([attribute]) => attribute !== THEME_ATTRIBUTE)),
        choiceAttributes(settings),
        `${name} = ${value}`,
      );
    }
  });
}

test('every choice together is applied as the engine would apply it', () => {
  const settings = patchAppearance(DEFAULT_APPEARANCE, {
    density: 'compact',
    effects: 'reduced',
    depth: 'strong',
    fontFamily: 'open-sans',
    fontWeight: 'medium',
    layout: { contentWidth: 'full', radius: 'sharp', cardStyle: 'flat', buttonStyle: 'flat', tableStyle: 'striped', iconSize: 'small', fieldStyle: 'outlined' },
    navbar: { style: 'solid', height: 'tall', position: 'scrolling' },
    sidebar: { state: 'overlay', position: 'end', style: 'solid' },
  });

  const { attributes } = boot({ stored: serializeAppearance(settings) });

  assert.deepEqual(Object.fromEntries(Object.entries(attributes).filter(([attribute]) => attribute !== THEME_ATTRIBUTE)), choiceAttributes(settings));
});

test('a choice it does not know, or one that is not text, is the default', () => {
  for (const bad of ['glittery', 3, null, ['dark'], { toString: 'x' }, '__proto__', 'constructor']) {
    const stored = JSON.stringify({
      ...DEFAULT_APPEARANCE,
      depth: bad,
      fontFamily: bad,
      layout: { ...DEFAULT_APPEARANCE.layout, radius: bad, cardStyle: bad },
      navbar: bad,
      sidebar: { state: bad },
    });
    const { attributes } = boot({ stored });

    assert.deepEqual(
      Object.fromEntries(Object.entries(attributes).filter(([attribute]) => attribute !== THEME_ATTRIBUTE)),
      choiceAttributes(DEFAULT_APPEARANCE),
      JSON.stringify(bad),
    );
  }
});

// --- colours --------------------------------------------------------------------------------------------------------------------

test('a chosen brand colour is painted from the cache the engine wrote, with no colour maths of its own', () => {
  const { variables } = boot({ stored: seeded({ primary: '#7c3aed' }) });

  assert.deepEqual(
    Object.keys(variables).sort(),
    SEED_VARIABLE_NAMES.filter((name) => name.startsWith('--erp-seed-primary-')).sort(),
  );
  assert.equal(variables['--erp-seed-primary-light-fill'], '#7c3aed');
});

test('no colour, no variables', () => {
  assert.deepEqual(boot({ stored: saved({}) }).variables, {});
});

test('every custom property the engine can write is applied, exactly as written', () => {
  const written = palette.paletteVariables({ primary: '#7c3aed', secondary: '#0d9488', accent: '#facc15', background: '#0a1a2f', text: '#e8eef7' });
  const lightPage = palette.paletteVariables({ ...NO_SEEDS, background: '#fffbe6', text: '#3a2a10', secondary: '#e11d48' });

  assert.deepEqual(boot({ stored: seeded({ primary: '#7c3aed', secondary: '#0d9488', accent: '#facc15', background: '#0a1a2f', text: '#e8eef7' }, { mode: 'dark' }) }).variables, written);
  assert.deepEqual(boot({ stored: seeded({ background: '#fffbe6', text: '#3a2a10', secondary: '#e11d48' }, { mode: 'light' }) }).variables, lightPage);

  // Between them, the two cover every name the engine has.
  const covered = new Set([...Object.keys(written), ...Object.keys(lightPage)]);
  assert.deepEqual(
    SEED_VARIABLE_NAMES.filter((name) => !covered.has(name)),
    [],
  );
});

test('a page background of the person\'s own sets the theme by its own colour, and the mode and the operating system do not', () => {
  const dark = seeded({ background: '#0a1a2f' }, { mode: 'light' });
  const light = seeded({ background: '#fffbe6' }, { mode: 'dark' });

  assert.equal(boot({ stored: dark, systemDark: false }).attributes[THEME_ATTRIBUTE], 'dark');
  assert.equal(boot({ stored: light, systemDark: true }).attributes[THEME_ATTRIBUTE], 'light');
  assert.equal(boot({ stored: seeded({ background: '#fffbe6' }, { mode: 'system' }), systemDark: true }).attributes[THEME_ATTRIBUTE], 'light');
});

test('a theme that is claimed without a page background in the cache is not believed', () => {
  const stored = JSON.stringify({ ...DEFAULT_APPEARANCE, mode: 'light', family: 'dark', cache: {} });

  assert.equal(boot({ stored }).attributes[THEME_ATTRIBUTE], 'light');
});

test('it only applies variables of exactly the expected name and shape', () => {
  const stored = JSON.stringify({
    ...DEFAULT_APPEARANCE,
    cache: {
      '--erp-color-bg': '#ff0000', // not a seed variable
      '--erp-seed-primary-light-fill': '#7c3aed', // fine
      '--erp-seed-primary-dark-fill': 'red', // not a hex colour
      '--erp-seed-primary-dark-on': '#fff', // short hex is not what the engine writes
      '--erp-seed-primary-light-text': 'url(https://example.com/x)', // arbitrary CSS
      '--erp-seed-primary-light-bogus': '#000000', // unknown tone
      '--erp-seed-primary-light-hover': '#7c3aed; --erp-color-bg: red', // a second declaration
      '--erp-seed-bg': '#ffffff url(x)', // not a plain colour
      '--erp-seed-shade-rgb': '150 166 192', // fine
      '--erp-seed-glass-rgb': '300 1 1', // not a colour
      '--erp-seed-surface': '1 2 3', // r g b is only for the two that are channels
      '--erp-seed-text-light-base': '#222222', // fine
      '--erp-seed-text-neon-base': '#222222', // unknown theme
      '--erp-seed-glow-secondary-light': '#9678ff', // fine
      '--erp-seed-glow-primary-light': '#9678ff', // unknown role
    },
  });

  assert.deepEqual(boot({ stored }).variables, {
    '--erp-seed-primary-light-fill': '#7c3aed',
    '--erp-seed-shade-rgb': '150 166 192',
    '--erp-seed-text-light-base': '#222222',
    '--erp-seed-glow-secondary-light': '#9678ff',
  });
});

for (const [name, input] of [
  ['unparseable text', { stored: 'not json' }],
  ['another version of the settings', { stored: JSON.stringify({ version: 2, mode: 'dark' }) }],
  ['a value that is not an object', { stored: '"dark"' }],
  ['a cache that is not an object', { stored: JSON.stringify({ version: 1, cache: 'x' }) }],
  ['storage that throws (blocked, private mode)', { storageThrows: true }],
  ['a browser without matchMedia', { matchMediaThrows: true }],
]) {
  test(`it never throws and still sets a theme: ${name}`, () => {
    const { attributes } = boot(input);

    assert.ok(['light', 'dark'].includes(attributes[THEME_ATTRIBUTE]));
    assert.ok(['comfortable', 'compact'].includes(attributes[DENSITY_ATTRIBUTE]));
    assert.ok(['full', 'reduced', 'off'].includes(attributes[EFFECTS_ATTRIBUTE]));
    assert.deepEqual(
      Object.fromEntries(Object.entries(attributes).filter(([attribute]) => attribute !== THEME_ATTRIBUTE)),
      choiceAttributes(DEFAULT_APPEARANCE),
    );
  });
}

test('unusable settings fall back to light and comfortable', () => {
  const { attributes } = boot({ stored: JSON.stringify({ version: 2, mode: 'dark', density: 'compact' }), systemDark: false });

  assert.equal(attributes[THEME_ATTRIBUTE], 'light');
  assert.equal(attributes[DENSITY_ATTRIBUTE], 'comfortable');
  assert.equal(attributes[EFFECTS_ATTRIBUTE], 'full');
});

test('index.html loads it as a blocking script before the application', () => {
  const html = readFileSync(join(root, 'src/index.html'), 'utf8');
  const scriptTag = /<script src="theme-boot\.js"><\/script>/.exec(html);

  assert.ok(scriptTag, 'index.html must load theme-boot.js');
  assert.ok(html.indexOf('theme-boot.js') < html.indexOf('<erp-root>'), 'the script must come before the application root');
  assert.ok(!/<script[^>]*\b(async|defer|type="module")/.test(scriptTag[0]), 'it must be blocking');
});
