// public/theme-boot.js runs before Angular and before the first paint. It cannot import anything, so its copy of the contract
// (storage key, attribute names, stored shape) is checked here against the real engine code in src/app/theme/appearance.ts:
// the boot script is fed exactly what the engine writes, and must set exactly what the engine would.

import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { dirname, join, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import vm from 'node:vm';

// The application's TypeScript imports its neighbours without a file extension; let Node find the `.ts` files.
registerHooks({
  resolve(specifier, context, nextResolve) {
    if (/^\.\.?\//.test(specifier) && !/\.[a-z]+$/i.test(specifier)) {
      try {
        return nextResolve(`${specifier}.ts`, context);
      } catch {
        // fall through to the normal resolution and its error
      }
    }
    return nextResolve(specifier, context);
  },
});

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const appearance = await import('../src/app/theme/appearance.ts');
const { APPEARANCE_STORAGE_KEY, DEFAULT_APPEARANCE, DENSITY_ATTRIBUTE, EFFECTS_ATTRIBUTE, SEED_VARIABLE_NAMES, TEXT_SCALES, TEXT_SCALE_VALUES, TEXT_SCALE_VARIABLE, THEME_ATTRIBUTE, serializeAppearance } = appearance;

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

test('nothing saved: follows the operating system', () => {
  assert.equal(boot({ systemDark: false }).attributes[THEME_ATTRIBUTE], 'light');
  assert.equal(boot({ systemDark: true }).attributes[THEME_ATTRIBUTE], 'dark');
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

test('a chosen brand colour is painted from the cache the engine wrote, with no colour maths of its own', () => {
  const { variables } = boot({ stored: saved({ seeds: { primary: '#7c3aed' } }) });

  assert.deepEqual(Object.keys(variables).sort(), [...SEED_VARIABLE_NAMES].sort());
  assert.equal(variables['--erp-seed-primary-light-fill'], '#7c3aed');
});

test('no brand colour, no variables', () => {
  assert.deepEqual(boot({ stored: saved({}) }).variables, {});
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
    },
  });

  assert.deepEqual(boot({ stored }).variables, { '--erp-seed-primary-light-fill': '#7c3aed' });
});

for (const [name, input] of [
  ['unparseable text', { stored: 'not json' }],
  ['another version of the settings', { stored: JSON.stringify({ version: 2, mode: 'dark' }) }],
  ['a value that is not an object', { stored: '"dark"' }],
  ['storage that throws (blocked, private mode)', { storageThrows: true }],
  ['a browser without matchMedia', { matchMediaThrows: true }],
]) {
  test(`it never throws and still sets a theme: ${name}`, () => {
    const { attributes } = boot(input);

    assert.ok(['light', 'dark'].includes(attributes[THEME_ATTRIBUTE]));
    assert.ok(['comfortable', 'compact'].includes(attributes[DENSITY_ATTRIBUTE]));
    assert.ok(['full', 'reduced', 'off'].includes(attributes[EFFECTS_ATTRIBUTE]));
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
