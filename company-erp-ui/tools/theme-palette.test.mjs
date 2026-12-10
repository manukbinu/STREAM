// The colours a person chooses, audited. tools/theme-tokens.test.mjs proves that the built-in colours in the stylesheet read; this proves the same of
// the ones the theme engine derives from the five seeds (src/app/theme/palette.ts, contrast.ts), over a grid of backgrounds, texts and brand colours
// that includes the awkward ones (pure black, pure white, a mid-tone grey), with the same pairs, the same glass layers and the same thresholds:
//
//   - what the engine believes the built-in colours are, is what the stylesheet says they are (so a derived colour is derived from the right ones);
//   - for every combination that can be read at all, every pair the interface draws is readable: text on each surface, the boundary of a control,
//     every hue's label, text and fill, and text and fills on the glass layers over the canvas and its tints;
//   - a combination that cannot be read is found by `checkAppearance`, and `safeFallback` always gives one that can;
//   - what is written to the page is only what the boot script is willing to apply.

import './ts-hooks.mjs';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { MIN_TEXT_CONTRAST, MIN_UI_CONTRAST, contrastRatio, isLight, mix, parseHex, toHex } from '../src/app/theme/color.ts';
import { colorOf, environment, root, substituteVariables } from './css-tokens.mjs';

const { DEFAULT_APPEARANCE, patchAppearance } = await import('../src/app/theme/appearance.ts');
const { checkAppearance, safeFallback } = await import('../src/app/theme/contrast.ts');
const palette = await import('../src/app/theme/palette.ts');
const { BUILT_IN_SEEDS, DEFAULT_EXTRAS, DEFAULT_SURFACES, DEFAULT_TEXT, GLASS, HUES, NO_SEEDS, SEED_VARIABLE_NAMES, paletteVariables, resolvePalette } = palette;

const THEMES = ['light', 'dark'];
const rgb = (hex) => parseHex(hex);

test('what the engine takes the built-in colours to be is what the stylesheet says', () => {
  const surfaceTokens = { bg: 'bg', surface: 'surface', raised: 'surface-raised', sunken: 'surface-sunken', reference: 'reference', referenceText: 'reference-text' };
  const textTokens = { text: 'text', muted: 'text-muted', disabled: 'text-disabled', inverse: 'text-inverse' };
  const extraTokens = { borderStrong: 'border-strong', disabledBg: 'disabled-bg', disabledBorder: 'disabled-border' };

  for (const theme of THEMES) {
    for (const [key, token] of Object.entries(surfaceTokens)) {
      assert.equal(toHex(DEFAULT_SURFACES[theme][key]), toHex(colorOf(theme, token)), `${theme} surface ${key}`);
    }
    for (const [key, token] of Object.entries(textTokens)) {
      assert.equal(toHex(DEFAULT_TEXT[theme][key]), toHex(colorOf(theme, token)), `${theme} text ${key}`);
    }
    for (const [key, token] of Object.entries(extraTokens)) {
      assert.equal(toHex(DEFAULT_EXTRAS[theme][key]), toHex(colorOf(theme, token)), `${theme} ${key}`);
    }
  }
});

test('the worst-case glass the engine measures is at least as bad as the glass the tokens draw', () => {
  for (const theme of THEMES) {
    const env = environment(theme);
    const strengths = [...env.get('--erp-canvas-art').matchAll(/calc\((\d+(?:\.\d+)?)% \*/g)].map((match) => Number(match[1]) / 100);
    const alpha = Number(/calc\(([\d.]+) \+/.exec(env.get('--erp-glass-alpha'))?.[1]);

    assert.equal(GLASS[theme].alpha, alpha, `${theme}: the glass is this translucent at its most`);
    assert.ok(GLASS[theme].shift >= Math.max(...strengths) + 0.04 - 1e-9, `${theme}: the tints move the page by up to ${Math.max(...strengths)} and a little more where two overlap`);
  }
});

test('the built-in seed of every hue is the seed in tokens/_brand.scss', () => {
  const brand = readFileSync(join(root, 'src/app/theme/tokens/_brand.scss'), 'utf8');
  for (const hue of HUES) {
    const seed = new RegExp(`${hue}: \\(\\s*seed: (#[0-9a-f]{6})`, 'i').exec(brand)?.[1];
    assert.equal(BUILT_IN_SEEDS[hue], seed, hue);
  }
});

test('with no colour chosen the engine writes nothing, and the built-in colours read', () => {
  assert.deepEqual(paletteVariables(NO_SEEDS), {});
  assert.deepEqual(checkAppearance(DEFAULT_APPEARANCE), []);
  for (const mode of ['light', 'dark', 'system']) {
    assert.deepEqual(checkAppearance(patchAppearance(DEFAULT_APPEARANCE, { mode })), [], mode);
  }
});

// --- a grid of choices --------------------------------------------------------------------------------------------------------

const BACKGROUNDS = [null, '#ffffff', '#fffbe6', '#f4efe6', '#e8f1ff', '#d9e2ec', '#cbd5e1', '#0a1a2f', '#111111', '#1f2937', '#2d1b3d', '#000000', '#0f3d2e', '#7a8794'];
const TEXTS = [null, '#111111', '#3a2a10', '#e8eef7', '#ffffff', '#767676'];
const BRANDS = [null, '#7c3aed', '#facc15', '#00ffff', '#000000', '#ffffff', '#808080'];
const MODES = ['light', 'dark', 'system'];

/** A background so close to the middle of the scale that no text reads on it at 4.5:1 in every surface: those combinations are found, not promised. */
const isMidTone = (hex) => {
  const color = rgb(hex);
  return Math.max(contrastRatio(color, rgb('#000000')), contrastRatio(color, rgb('#ffffff'))) < 5.7;
};

function* combinations() {
  for (const background of BACKGROUNDS) {
    for (const text of TEXTS) {
      for (const primary of BRANDS) {
        yield { background, text, primary, secondary: null, accent: null };
      }
    }
  }
}

const settingsOf = (seeds, mode = 'light') => patchAppearance(DEFAULT_APPEARANCE, { mode, seeds: { ...NO_SEEDS, ...seeds } });

test('safeFallback always gives a combination that reads, whatever was chosen', () => {
  const failures = [];
  for (const seeds of combinations()) {
    for (const mode of MODES) {
      const repaired = safeFallback(settingsOf(seeds, mode));
      const remaining = checkAppearance(repaired).map((issue) => issue.id);
      if (remaining.length > 0) {
        failures.push({ seeds, mode, remaining });
      }
    }
  }
  assert.deepEqual(failures.slice(0, 5), []);
});

/** Every pair the interface draws on a page of the person's own that falls short of AA, for the colours they chose (`own`: whether their text itself reads). */
function failingPairs(seeds, theme) {
  const failures = [];
  const found = resolvePalette({ ...NO_SEEDS, ...seeds }, theme);
  const holders = [found.surfaces.bg, found.surfaces.surface, found.surfaces.raised, found.surfaces.sunken, found.surfaces.glass];
  const check = (pair, ratio, minimum) => ratio < minimum && failures.push({ seeds, theme, pair, ratio: ratio.toFixed(2) });

  for (const holder of holders) {
    check('text on a surface', contrastRatio(found.text.text, holder), MIN_TEXT_CONTRAST);
    check('muted text on a surface', contrastRatio(found.text.muted, holder), MIN_TEXT_CONTRAST);
    check('a control boundary', contrastRatio(found.borderStrong, holder), MIN_UI_CONTRAST);
  }
  check('inverse text on text', contrastRatio(found.text.inverse, found.text.text), MIN_TEXT_CONTRAST);

  for (const hue of HUES) {
    const tones = found.hues[hue];
    const [fill, hover, active, on, ink] = [tones.fill, tones.hover, tones.active, tones.on, tones.text].map(rgb);
    const subtle = mix(found.surfaces.referenceText, fill, 0.12);
    for (const tone of [fill, hover, active]) {
      check(`${hue}: a label on the fill`, contrastRatio(on, tone), MIN_TEXT_CONTRAST);
    }
    for (const holder of [found.surfaces.bg, found.surfaces.surface, found.surfaces.raised, found.surfaces.referenceText, found.surfaces.glass, subtle]) {
      check(`${hue}: text`, contrastRatio(ink, holder), MIN_TEXT_CONTRAST);
    }
    for (const holder of [found.surfaces.reference, found.surfaces.surface, found.surfaces.bg, found.surfaces.glass]) {
      check(`${hue}: a fill`, contrastRatio(fill, holder), MIN_UI_CONTRAST);
    }
  }
  return failures;
}

test('a page with a background of its own is readable: every text, boundary, label and fill, whenever the text itself is', () => {
  const failures = [];
  for (const seeds of combinations()) {
    if (seeds.background === null || isMidTone(seeds.background)) {
      continue;
    }
    // The one pair a person can get wrong: their text on their page, on the surfaces over it and on the glass over that.
    const { surfaces } = resolvePalette({ ...NO_SEEDS, ...seeds }, 'light');
    const holders = [surfaces.bg, surfaces.surface, surfaces.raised, surfaces.sunken, surfaces.glass];
    if (seeds.text !== null && holders.some((holder) => contrastRatio(rgb(seeds.text), holder) < MIN_TEXT_CONTRAST)) {
      continue;
    }
    for (const theme of THEMES) {
      failures.push(...failingPairs(seeds, theme));
    }
  }
  assert.deepEqual(failures.slice(0, 5), []);
});

test('a combination that cannot be read is never silent: whatever the audit above would fail on, the guard has an issue for', () => {
  const silent = [];
  for (const seeds of combinations()) {
    const found = THEMES.flatMap((theme) => failingPairs(seeds, theme));
    // Without a background of their own the surfaces are the built-in ones, whose hues the stylesheet draws (the token audit); only text can fail there.
    const relevant = seeds.background === null ? found.filter((failure) => failure.pair.includes('text') && !failure.pair.includes(':')) : found;
    for (const mode of MODES) {
      const settings = settingsOf(seeds, mode);
      const themes = seeds.background === null && mode !== 'system' ? [mode] : THEMES;
      if (relevant.some((failure) => themes.includes(failure.theme)) && checkAppearance(settings).length === 0) {
        silent.push({ seeds, mode });
      }
    }
  }
  assert.deepEqual(silent.slice(0, 5), []);
});

test('what checkAppearance finds is what is wrong, and a combination with nothing wrong has no issue', () => {
  const wrong = checkAppearance(settingsOf({ background: '#ffffff', text: '#fafafa' }));
  assert.deepEqual(wrong.map((issue) => issue.id), ['text', 'text-muted'].filter((id) => wrong.some((issue) => issue.id === id)));
  assert.ok(wrong.some((issue) => issue.id === 'text' && issue.ratio < 1.1 && issue.required === 4.5 && issue.advice === 'Make the text darker'));

  assert.deepEqual(checkAppearance(settingsOf({ background: '#0a1a2f', text: '#e8eef7' })), []);
  assert.deepEqual(checkAppearance(settingsOf({ background: '#fffbe6', text: '#3a2a10' })), []);

  // Match my device is checked in both themes: one text colour cannot read on the built-in light page and the built-in dark one.
  const both = checkAppearance(settingsOf({ text: '#3a2a10' }, 'system'));
  assert.deepEqual([...new Set(both.map((issue) => issue.theme))], ['dark']);
  assert.deepEqual(checkAppearance(settingsOf({ text: '#3a2a10' }, 'light')), []);
});

// --- the glass layers ---------------------------------------------------------------------------------------------------------

// A glass layer is translucent, so what is behind it shows through: the page, and the page with each tint of the canvas at the strength the gradient
// really uses (read from the tokens). The same measure as the glass audit of theme-tokens.test.mjs, for a page of the person's own.
const TINT_OVERLAP = 0.04;
const number = (text, pattern) => Number(new RegExp(pattern).exec(text)?.[1]);

function glassOver(seeds, theme) {
  const found = resolvePalette({ ...NO_SEEDS, ...seeds }, theme);
  const family = found.theme;
  const env = environment(family);
  const resolve = (name) => substituteVariables(`var(${name})`, env);
  const glassRgb = found.glass ?? rgb('#ffffff');
  const strengths = [...env.get('--erp-canvas-art').matchAll(/calc\((\d+(?:\.\d+)?)% \*/g)].map((match) => Number(match[1]) / 100);
  const tints = [
    rgb(found.hues.primary.fill),
    found.glow.secondary ?? rgb(resolve('--erp-canvas-tint-b')),
    found.glow.accent ?? rgb(resolve('--erp-canvas-tint-c')),
  ];
  const backdrops = [found.surfaces.bg, ...tints.map((tint, index) => mix(found.surfaces.bg, tint, strengths[index] + TINT_OVERLAP))];
  const alphas = [number(env.get('--erp-glass-alpha'), String.raw`calc\(([\d.]+) \+`), number(env.get('--erp-glass-solid-alpha'), String.raw`calc\(([\d.]+) \+`)];
  return { found, layers: alphas.flatMap((alpha) => backdrops.map((backdrop) => mix(backdrop, glassRgb, alpha))) };
}

test('text and the brand fill read on the glass over the canvas and its tints, on a page of the person\'s own', () => {
  const failures = [];
  for (const background of BACKGROUNDS.filter((value) => value !== null && !isMidTone(value))) {
    for (const [secondary, accent, primary] of [[null, null, null], ['#facc15', '#00ffff', '#7c3aed'], ['#000000', '#ffffff', '#facc15']]) {
      const seeds = { background, text: null, primary, secondary, accent };
      const { found, layers } = glassOver(seeds, 'light');
      for (const layer of layers) {
        for (const [name, color] of [['text', found.text.text], ['muted text', found.text.muted], ['link', rgb(found.hues.primary.text)]]) {
          const ratio = contrastRatio(color, layer);
          if (ratio < MIN_TEXT_CONTRAST) failures.push({ background, secondary, accent, primary, name, ratio: ratio.toFixed(2) });
        }
        const fill = contrastRatio(rgb(found.hues.primary.fill), layer);
        if (fill < MIN_UI_CONTRAST) failures.push({ background, secondary, accent, primary, name: 'primary fill', ratio: fill.toFixed(2) });
      }
    }
  }
  assert.deepEqual(failures.slice(0, 5), []);
});

// --- what reaches the page ----------------------------------------------------------------------------------------------------

test('only the custom properties the engine and the boot script both know are ever written, and only in the shape they accept', () => {
  const names = new Set(SEED_VARIABLE_NAMES);
  assert.equal(names.size, SEED_VARIABLE_NAMES.length, 'no name twice');

  const accepted = /^(#[0-9a-f]{6}|\d{1,3} \d{1,3} \d{1,3})$/;
  for (const seeds of combinations()) {
    for (const [name, value] of Object.entries(paletteVariables({ ...NO_SEEDS, ...seeds }))) {
      assert.ok(names.has(name), `${name} is not in SEED_VARIABLE_NAMES`);
      assert.match(value, accepted, name);
    }
  }
});

test('a chosen colour is written for both themes, a page background is written once, and the text is written only when it is chosen or implied', () => {
  const brand = paletteVariables({ ...NO_SEEDS, primary: '#7c3aed' });
  assert.equal(Object.keys(brand).length, 10);
  assert.ok(Object.keys(brand).every((name) => name.startsWith('--erp-seed-primary-')));

  const text = paletteVariables({ ...NO_SEEDS, text: '#3a2a10' });
  assert.deepEqual(Object.keys(text).sort(), SEED_VARIABLE_NAMES.filter((name) => name.startsWith('--erp-seed-text-')).sort());

  const page = paletteVariables({ ...NO_SEEDS, background: '#fffbe6' });
  assert.ok('--erp-seed-bg' in page && '--erp-seed-surface-raised' in page && '--erp-seed-shade-rgb' in page);
  assert.equal(page['--erp-seed-glass-rgb'], '255 255 255', 'a light page has white glass, written so that a region of the dark theme inside it has the page\'s glass');
  assert.ok('--erp-seed-success-light-fill' in page && '--erp-seed-info-dark-text' in page, 'the status colours move on a page of the person\'s own');

  const dark = paletteVariables({ ...NO_SEEDS, background: '#0a1a2f' });
  assert.ok('--erp-seed-glass-rgb' in dark && !('--erp-seed-shade-rgb' in dark));
  assert.equal(isLight(rgb('#fffbe6')), true);
});
