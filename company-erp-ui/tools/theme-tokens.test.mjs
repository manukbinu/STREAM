// The design tokens, audited as compiled CSS. This is what keeps "light and dark both look right" and "one change restyles
// everything" true after the next person edits a colour:
//
//   - every text, icon and control colour pair meets WCAG 2.2 AA in both themes;
//   - the built-in brand and status tones are exactly what the theme engine's own maths (src/app/theme/color.ts) produces,
//     so the CSS fallbacks and the engine can never drift apart;
//   - the surfaces the engine measures against are the surfaces the tokens define;
//   - light and dark define the same tokens, and the "no script" dark fallback equals the dark theme;
//   - every var(--erp-*) used anywhere in a stylesheet is a token that exists (a typo fails here, not silently in the browser).
//
// Node runs color.ts directly (type stripping), so the engine and this audit share one implementation.

import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import * as sass from 'sass';
import { INK, MIN_TEXT_CONTRAST, MIN_UI_CONTRAST, SURFACE, contrastRatio, deriveBrandTones, mix, parseHex, toHex } from '../src/app/theme/color.ts';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const sourceDir = join(root, 'src');
const css = sass.compile(join(sourceDir, 'app/theme/_tokens.scss')).css;

// --- a just-enough CSS reader -------------------------------------------------------------------------------------------

function parseDeclarations(body) {
  const declarations = new Map();
  for (const part of body.split(';')) {
    const colon = part.indexOf(':');
    if (colon > 0) {
      declarations.set(part.slice(0, colon).trim(), part.slice(colon + 1).trim());
    }
  }
  return declarations;
}

/** Flat list of `{ media, selectors, declarations }`; the compiled tokens only nest rules inside @media. */
function parseRules(text) {
  const source = text.replace(/\/\*[\s\S]*?\*\//g, '');
  const rules = [];
  let position = 0;

  const readBlock = (media) => {
    while (position < source.length) {
      const open = source.indexOf('{', position);
      const close = source.indexOf('}', position);

      if (open === -1 || (close !== -1 && close < open)) {
        position = close === -1 ? source.length : close + 1;
        return;
      }

      const header = source.slice(position, open).trim();
      if (header.startsWith('@media')) {
        position = open + 1;
        readBlock(header);
        continue;
      }

      const end = source.indexOf('}', open);
      rules.push({
        media,
        selectors: header.split(',').map((selector) => selector.trim()),
        declarations: parseDeclarations(source.slice(open + 1, end)),
      });
      position = end + 1;
    }
  };

  readBlock('');
  return rules;
}

const rules = parseRules(css);

/** The custom properties in force on an element in `mode`: :root's, overlaid by the dark theme's when asked for. */
function environment(mode) {
  const env = new Map();
  const layer = (rule) => {
    for (const [name, value] of rule.declarations) {
      if (name.startsWith('--')) {
        env.set(name, value);
      }
    }
  };

  rules.filter((rule) => !rule.media && rule.selectors.includes(':root')).forEach(layer);
  if (mode === 'dark') {
    rules.filter((rule) => !rule.media && rule.selectors.includes('[data-theme=dark]')).forEach(layer);
  }
  return env;
}

/** The text between the parentheses of the call that opens at `start` (the index of its "("), and where it ends. */
function readCall(text, start) {
  let depth = 0;
  for (let index = start; index < text.length; index++) {
    if (text[index] === '(') depth++;
    if (text[index] === ')' && --depth === 0) {
      return { inner: text.slice(start + 1, index), end: index + 1 };
    }
  }
  throw new Error(`unbalanced parentheses in: ${text}`);
}

function splitTopLevel(text, separator = ',') {
  const parts = [];
  let depth = 0;
  let current = '';
  for (const character of text) {
    if (character === '(') depth++;
    if (character === ')') depth--;
    if (character === separator && depth === 0) {
      parts.push(current.trim());
      current = '';
    } else {
      current += character;
    }
  }
  parts.push(current.trim());
  return parts;
}

/** Replaces every var(--x, fallback) with what it resolves to. A name that is not defined falls back, as in a browser. */
function substituteVariables(value, env) {
  let result = value;
  for (let index = result.indexOf('var('); index !== -1; index = result.indexOf('var(')) {
    const { inner, end } = readCall(result, index + 3);
    const [name, ...fallback] = splitTopLevel(inner);
    const replacement = env.has(name)
      ? substituteVariables(env.get(name), env)
      : fallback.length > 0
        ? substituteVariables(fallback.join(','), env)
        : assert.fail(`${name} is used but not defined`);
    result = result.slice(0, index) + replacement + result.slice(end);
  }
  return result;
}

/** A resolved colour expression as an Rgb: `#hex` or `color-mix(in srgb, a p%, b p%)`. */
function toColor(expression) {
  const text = expression.trim();
  const hex = parseHex(text);
  if (hex) {
    return hex;
  }

  assert.ok(text.startsWith('color-mix('), `cannot evaluate colour: ${text}`);
  const { inner } = readCall(text, 'color-mix'.length);
  const [space, first, second] = splitTopLevel(inner);
  assert.equal(space, 'in srgb', 'only srgb mixing is audited; it is what color.ts implements');

  const part = (argument) => {
    const match = /^(.*?)(?:\s+(\d+(?:\.\d+)?)%)?$/.exec(argument);
    return { color: toColor(match[1]), percent: match[2] === undefined ? undefined : Number(match[2]) };
  };
  const a = part(first);
  const b = part(second);
  const percentB = b.percent ?? (a.percent === undefined ? 50 : 100 - a.percent);
  return mix(a.color, b.color, percentB / 100);
}

const colorOf = (mode, token) => toColor(substituteVariables(`var(--erp-color-${token})`, environment(mode)));

// --- the tests ----------------------------------------------------------------------------------------------------------

const HUES = ['primary', 'success', 'warning', 'danger', 'info'];

test('the surfaces the engine measures against are the surfaces the tokens define', () => {
  for (const mode of ['light', 'dark']) {
    assert.equal(toHex(colorOf(mode, 'surface')), toHex(SURFACE[mode]), `SURFACE.${mode} in color.ts must equal --erp-color-surface`);
  }
});

test('the ink colour is the darkest neutral', () => {
  assert.equal(toHex(INK), environment('light').get('--erp-neutral-950'));
});

test('the built-in brand and status tones are exactly what the engine derives from their seeds', () => {
  const brand = readFileSync(join(sourceDir, 'app/theme/tokens/_brand.scss'), 'utf8');

  for (const hue of HUES) {
    const seed = new RegExp(`${hue}: \\(\\s*seed: (#[0-9a-f]{6})`, 'i').exec(brand)?.[1];
    assert.ok(seed, `no seed for ${hue} in tokens/_brand.scss`);

    for (const mode of ['light', 'dark']) {
      const expected = deriveBrandTones(parseHex(seed), SURFACE[mode]);
      const env = environment(mode);
      const actual = {
        fill: toHex(toColor(substituteVariables(`var(--erp-color-${hue})`, env))),
        hover: toHex(toColor(substituteVariables(`var(--erp-color-${hue}-hover)`, env))),
        active: toHex(toColor(substituteVariables(`var(--erp-color-${hue}-active)`, env))),
        on: toHex(toColor(substituteVariables(`var(--erp-color-on-${hue})`, env))),
        text: toHex(toColor(substituteVariables(`var(--erp-color-${hue}-text)`, env))),
      };

      assert.deepEqual(
        actual,
        expected,
        `${hue} (${mode}) in tokens/_brand.scss is out of date. Run: node tools/derive-tones.mjs --write`,
      );
    }
  }
});

/** [foreground, background]: text and icons that must be readable, WCAG 1.4.3. */
const TEXT_PAIRS = [
  ...['bg', 'surface', 'surface-raised', 'surface-sunken', 'surface-hover', 'surface-active'].map((background) => ['text', background]),
  ...['bg', 'surface', 'surface-raised', 'surface-sunken'].map((background) => ['text-muted', background]),
  ['text-inverse', 'text'],
  ...['bg', 'surface', 'surface-raised'].map((background) => ['link', background]),
  ...HUES.flatMap((hue) => [
    [`on-${hue}`, hue],
    [`on-${hue}`, `${hue}-hover`],
    [`on-${hue}`, `${hue}-active`],
    [`${hue}-text`, 'surface'],
    [`${hue}-text`, 'bg'],
    [`${hue}-text`, `${hue}-subtle`],
  ]),
];

/** [foreground, background]: control boundaries, focus indicators and graphics, WCAG 1.4.11. */
const UI_PAIRS = [
  ...HUES.flatMap((hue) => [[hue, 'surface']]),
  ['primary', 'bg'],
  ['border-strong', 'surface'],
  ['border-strong', 'bg'],
  ['focus-ring', 'surface'],
  ['focus-ring', 'bg'],
  ['focus-ring', 'surface-raised'],
];

for (const mode of ['light', 'dark']) {
  test(`${mode}: every text colour pair meets WCAG AA (4.5:1)`, () => {
    const failures = TEXT_PAIRS.map(([foreground, background]) => ({
      pair: `${foreground} on ${background}`,
      ratio: contrastRatio(colorOf(mode, foreground), colorOf(mode, background)),
    })).filter(({ ratio }) => ratio < MIN_TEXT_CONTRAST);

    assert.deepEqual(failures, []);
  });

  test(`${mode}: every control boundary, focus ring and fill meets WCAG AA (3:1)`, () => {
    const failures = UI_PAIRS.map(([foreground, background]) => ({
      pair: `${foreground} on ${background}`,
      ratio: contrastRatio(colorOf(mode, foreground), colorOf(mode, background)),
    })).filter(({ ratio }) => ratio < MIN_UI_CONTRAST);

    assert.deepEqual(failures, []);
  });
}

test('light and dark define exactly the same colour and shadow tokens', () => {
  const names = (selector) =>
    [...rules.find((rule) => !rule.media && rule.selectors.includes(selector)).declarations.keys()].filter((name) => name.startsWith('--')).sort();

  assert.deepEqual(names('[data-theme=dark]'), names('[data-theme=light]'));
});

test('the "no script" dark fallback is the dark theme', () => {
  const dark = rules.find((rule) => !rule.media && rule.selectors.includes('[data-theme=dark]'));
  const fallback = rules.find((rule) => rule.media.includes('prefers-color-scheme: dark') && rule.selectors.includes(':root:not([data-theme])'));

  assert.ok(fallback, 'missing @media (prefers-color-scheme: dark) { :root:not([data-theme]) }');
  assert.deepEqual([...fallback.declarations], [...dark.declarations]);
});

test('printing forces the light theme', () => {
  const light = rules.find((rule) => !rule.media && rule.selectors.includes('[data-theme=light]'));
  const print = rules.find((rule) => rule.media.includes('print') && rule.selectors.includes('[data-theme]'));

  assert.ok(print, 'missing @media print { [data-theme] }');
  assert.deepEqual([...print.declarations], [...light.declarations]);
});

function* stylesheets(directory) {
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      yield* stylesheets(path);
    } else if (entry.name.endsWith('.scss')) {
      yield path;
    }
  }
}

test('every --erp-* variable a stylesheet uses is defined somewhere', () => {
  const defined = new Set([...rules.flatMap((rule) => [...rule.declarations.keys()])].filter((name) => name.startsWith('--erp-')));
  const used = new Map();
  const collect = (text, where) => {
    // A name followed by `#{` is an interpolation in the Sass source (var(--erp-color-#{$name})): the compiled CSS covers it.
    for (const match of text.matchAll(/var\(\s*(--erp-[a-z0-9-]+)(?![a-z0-9-]|#\{)/g)) {
      used.set(match[1], where);
    }
  };

  collect(css, 'the compiled tokens');
  for (const file of stylesheets(sourceDir)) {
    const text = readFileSync(file, 'utf8');
    // A component may declare its own hooks (a custom property it documents for its users to set); those count as defined.
    for (const match of text.matchAll(/^\s*(--erp-[a-z0-9-]+)\s*:/gm)) {
      defined.add(match[1]);
    }
    collect(text, relative(root, file));
  }

  // Written at run time by the theme engine on <html>, with a built-in fallback at every use.
  const writtenByTheEngine = /^--erp-seed-/;
  const missing = [...used].filter(([name]) => !defined.has(name) && !writtenByTheEngine.test(name)).map(([name, where]) => `${name} (in ${where})`);

  assert.deepEqual(missing, []);
});
