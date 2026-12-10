// The design tokens, audited as compiled CSS. This is what keeps "light and dark both look right" and "one change restyles
// everything" true after the next person edits a colour:
//
//   - every text, icon and control colour pair meets WCAG 2.2 AA in both themes, on every surface it can sit on, including the
//     glass layers at their most translucent over the canvas (docs/adr/0014);
//   - the built-in brand and status tones (primary, secondary, accent, success, warning, danger, info) are exactly what the theme engine's own
//     maths (src/app/theme/color.ts) produces, so the CSS fallbacks and the engine can never drift apart;
//   - the surfaces the engine measures against are the surfaces the tokens define;
//   - light and dark define the same tokens, and the "no script" dark fallback equals the dark theme;
//   - every var(--erp-*) used anywhere in a stylesheet is a token that exists (a typo fails here, not silently in the browser).
//
// Node runs color.ts directly (type stripping), so the engine and this audit share one implementation.

import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { test } from 'node:test';
import { INK, MIN_TEXT_CONTRAST, MIN_UI_CONTRAST, SURFACE, TEXT_SURFACE, contrastRatio, deriveBrandTones, mix, parseHex, toHex } from '../src/app/theme/color.ts';
import { colorOf, css, environment, readCall, rules, root, sourceDir, splitTopLevel, substituteVariables, toColor } from './css-tokens.mjs';

// --- the tests ----------------------------------------------------------------------------------------------------------

const HUES = ['primary', 'secondary', 'accent', 'success', 'warning', 'danger', 'info'];

test('the surfaces the engine measures against are the surfaces the tokens define', () => {
  for (const mode of ['light', 'dark']) {
    assert.equal(toHex(colorOf(mode, 'reference')), toHex(SURFACE[mode]), `SURFACE.${mode} in color.ts must equal --erp-color-reference`);
    assert.equal(
      toHex(colorOf(mode, 'reference-text')),
      toHex(TEXT_SURFACE[mode]),
      `TEXT_SURFACE.${mode} in color.ts must equal --erp-color-reference-text`,
    );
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
      const expected = deriveBrandTones(parseHex(seed), SURFACE[mode], TEXT_SURFACE[mode]);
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

// The surfaces that hold things. `reference` and `reference-text` are what the brand tones are measured on (see color.ts); every
// surface listed below must be no more demanding than them.
const SURFACES = ['bg', 'surface', 'surface-raised', 'surface-sunken'];

/**
 * [foreground, background]: text and icons that must be readable, WCAG 1.4.3.
 *
 * Neutral text is checked on every surface. Text in a brand or status hue is checked on the surfaces it can sit on: not on the
 * inset wells, which hold the text a person types, not links.
 */
const TEXT_PAIRS = [
  ...[...SURFACES, 'surface-hover', 'surface-active'].map((background) => ['text', background]),
  ...[...SURFACES, 'surface-hover', 'surface-active'].map((background) => ['text-muted', background]),
  ['text-inverse', 'text'],
  ...['bg', 'surface', 'surface-raised', 'reference-text'].map((background) => ['link', background]),
  ...HUES.flatMap((hue) => [
    [`on-${hue}`, hue],
    [`on-${hue}`, `${hue}-hover`],
    [`on-${hue}`, `${hue}-active`],
    ...['surface', 'bg', 'surface-raised', 'reference-text', `${hue}-subtle`].map((background) => [`${hue}-text`, background]),
  ]),
];

/**
 * [foreground, background]: control boundaries, focus indicators and graphics, WCAG 1.4.11.
 *
 * A fill is its own surface, so it is never drawn on a raised control or in a well. The boundary of a control that is identified
 * by something other than its text (an input) and the focus ring are checked on every surface.
 */
const UI_PAIRS = [
  ...HUES.flatMap((hue) => [
    [hue, 'reference'],
    [hue, 'surface'],
    [hue, 'bg'],
  ]),
  ...SURFACES.map((background) => ['border-strong', background]),
  ...SURFACES.map((background) => ['focus-ring', background]),
  // The slider's fill runs along a well, and the boundary of a control sits on the well it bounds.
  ['primary', 'surface-sunken'],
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

/** Declarations as comparable pairs: the same value indented differently (nested in a media query) is still the same value. */
const declarationsOf = (rule) => [...rule.declarations].map(([name, value]) => [name, value.replace(/\s+/g, ' ').trim()]);

test('the "no script" dark fallback is the dark theme', () => {
  const dark = rules.find((rule) => !rule.media && rule.selectors.includes('[data-theme=dark]'));
  const fallback = rules.find((rule) => rule.media.includes('prefers-color-scheme: dark') && rule.selectors.includes(':root:not([data-theme])'));

  assert.ok(fallback, 'missing @media (prefers-color-scheme: dark) { :root:not([data-theme]) }');
  assert.deepEqual(declarationsOf(fallback), declarationsOf(dark));
});

/** A value with every `var(--erp-seed-x, fallback)` replaced by its fallback: what the stylesheet says where the person's own colours do not apply. */
function withoutSeeds(value) {
  let result = value;
  for (let index = result.indexOf('var(--erp-seed-'); index !== -1; index = result.indexOf('var(--erp-seed-')) {
    const { inner, end } = readCall(result, index + 3);
    const [, ...fallback] = splitTopLevel(inner);
    result = result.slice(0, index) + withoutSeeds(fallback.join(',')) + result.slice(end);
  }
  return result;
}

// Printing is on white paper in the built-in colours: the colours a person chose (the engine's `--erp-seed-*`) are for the screen, and light text
// on a dark page of their own would print as light text on white.
test('printing forces the light theme, in the built-in colours', () => {
  const light = rules.find((rule) => !rule.media && rule.selectors.includes('[data-theme=light]'));
  const print = rules.find((rule) => rule.media.includes('print') && rule.selectors.includes('[data-theme]'));

  assert.ok(print, 'missing @media print { [data-theme] }');
  assert.deepEqual(
    declarationsOf(print),
    declarationsOf(light).map(([name, value]) => [name, withoutSeeds(value)]),
  );
  assert.ok(![...print.declarations.values()].some((value) => value.includes('--erp-seed-')), 'the print rule must not read the person\'s colours');
});

// --- glass ----------------------------------------------------------------------------------------------------------------
// A glass layer is translucent, so what is behind it shows through. The audit measures its contents against the layer composited
// over the page colour and over the page colour with each canvas tint at its strongest, at the layer's most translucent (the
// effects level only ever makes it more opaque).

/** Where two tints overlap they add up a little; the audit allows for it on top of each tint's own strength. */
const TINT_OVERLAP = 0.04;

const number = (text, pattern) => Number(new RegExp(pattern).exec(text)?.[1]);

function glassLayers(mode) {
  const env = environment(mode);
  const resolve = (name) => substituteVariables(`var(${name})`, env);
  const [r, g, b] = resolve('--erp-glass-rgb').split(/\s+/).map(Number);
  const bg = colorOf(mode, 'bg');
  // The three tints and the strength each is mixed in at, read from the canvas gradient itself: `calc(<strength>% * (1 - ...))`.
  const tints = [colorOf(mode, 'primary'), parseHex(resolve('--erp-canvas-tint-b')), parseHex(resolve('--erp-canvas-tint-c'))];
  const strengths = [...env.get('--erp-canvas-art').matchAll(/calc\((\d+(?:\.\d+)?)% \*/g)].map((match) => Number(match[1]) / 100);
  assert.equal(strengths.length, tints.length, 'could not read the canvas tint strengths from the tokens');
  const backdrops = [bg, ...tints.map((tint, index) => mix(bg, tint, strengths[index] + TINT_OVERLAP))];

  // `calc(<most translucent> + <rest> * var(--erp-opaque))`: with no opacity added, the first number is the alpha.
  const layers = {
    glass: number(env.get('--erp-glass-alpha'), String.raw`calc\(([\d.]+) \+`),
    'glass-solid': number(env.get('--erp-glass-solid-alpha'), String.raw`calc\(([\d.]+) \+`),
  };
  assert.ok(Object.values(layers).every((alpha) => alpha > 0 && alpha <= 1), 'could not read the glass alphas from the tokens');

  return Object.entries(layers).flatMap(([name, alpha]) => backdrops.map((backdrop, index) => ({ name: `${name} over backdrop ${index}`, color: mix(backdrop, { r, g, b }, alpha) })));
}

for (const mode of ['light', 'dark']) {
  test(`${mode}: text on a glass layer meets WCAG AA, over the canvas and its tints`, () => {
    const failures = glassLayers(mode).flatMap(({ name, color }) =>
      ['text', 'text-muted', 'link', 'primary-text']
        .map((token) => ({ pair: `${token} on ${name}`, ratio: contrastRatio(colorOf(mode, token), color) }))
        .filter(({ ratio }) => ratio < MIN_TEXT_CONTRAST),
    );

    assert.deepEqual(failures, []);
  });

  test(`${mode}: the brand fill still stands out from a glass layer (3:1)`, () => {
    const failures = glassLayers(mode)
      .map(({ name, color }) => ({ pair: `primary on ${name}`, ratio: contrastRatio(colorOf(mode, 'primary'), color) }))
      .filter(({ ratio }) => ratio < MIN_UI_CONTRAST);

    assert.deepEqual(failures, []);
  });
}

test('the effects levels only ever make the glass more opaque, never less', () => {
  const effects = rules.filter((rule) => !rule.media && rule.selectors.some((selector) => selector.startsWith('[data-effects=')));
  const opaque = new Map(effects.map((rule) => [rule.selectors[0], Number(rule.declarations.get('--erp-opaque'))]));

  assert.ok(opaque.get('[data-effects=reduced]') > 0, 'reduced must add opacity');
  assert.equal(opaque.get('[data-effects=off]'), 1, 'off must be fully opaque');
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

// --- the sign-in page ------------------------------------------------------------------------------------------------------
// Its colours (tokens/_sign-in.scss) are the logo's, not the engine's, so they are measured here: the button, the focus ring and the frame in
// both themes, and the text of the product panel over its overlay with nothing but a white picture behind it.

/** The custom properties on the sign-in page in `mode`: the theme's, overlaid by the region's. */
function signInEnvironment(mode) {
  const env = environment(mode);
  const region = rules.filter((rule) => !rule.media && rule.selectors.includes(`.erp-sign-in[data-theme=${mode}]`));
  assert.ok(region.length > 0, `missing .erp-sign-in[data-theme=${mode}]`);
  region.forEach((rule) => rule.declarations.forEach((value, name) => env.set(name, value)));
  return env;
}

for (const mode of ['light', 'dark']) {
  test(`${mode}: the sign-in page's button, link, focus ring and frame meet WCAG AA`, () => {
    const env = signInEnvironment(mode);
    const colour = (token) => toColor(substituteVariables(`var(--erp-${token})`, env));
    const measure = (pairs) => pairs.map(([front, back]) => ({ pair: `${front} on ${back}`, ratio: contrastRatio(colour(front), colour(back)) }));

    const text = measure([
      ['color-on-primary', 'color-primary'],
      ['color-on-primary', 'color-primary-hover'],
      ['color-on-primary', 'color-primary-active'],
      ['color-primary-text', 'color-surface'],
    ]);
    assert.deepEqual(text.filter(({ ratio }) => ratio < MIN_TEXT_CONTRAST), []);

    const graphics = measure([
      ['color-focus-ring', 'color-surface'],
      ['color-focus-ring', 'sign-in-page-bg'],
      ['sign-in-frame-color', 'sign-in-page-bg'],
      ['color-primary', 'color-surface'],
    ]);
    assert.deepEqual(graphics.filter(({ ratio }) => ratio < MIN_UI_CONTRAST), []);
  });
}

test('the text of the sign-in product panel reads over its overlay, even with a white picture behind it', () => {
  const env = environment('light');
  const colour = (token) => toColor(substituteVariables(`var(--erp-sign-in-${token})`, env));
  const white = { r: 255, g: 255, b: 255 };
  const stops = [...env.get('--erp-sign-in-panel-overlay').matchAll(/rgb\((\d+) (\d+) (\d+) \/ (\d+)%\)/g)].map(([, r, g, b, alpha]) => ({
    color: { r: Number(r), g: Number(g), b: Number(b) },
    alpha: Number(alpha) / 100,
  }));
  assert.equal(stops.length, 4, 'could not read the overlay from the tokens');
  const card = Number(/\/ (\d+)%\)/.exec(env.get('--erp-sign-in-card-bg'))[1]) / 100;
  // The last stop is the upper-right corner, where nothing is written; everything that is written is under the other three, some of it on the glass card.
  const behindText = stops.slice(0, -1).map(({ color, alpha }) => mix(white, color, alpha));
  const backgrounds = [...behindText, ...behindText.map((background) => mix(background, white, card))];

  const failures = backgrounds
    .flatMap((background) => ['panel-text', 'panel-text-muted'].map((token) => ({ pair: `${token} on ${toHex(background)}`, ratio: contrastRatio(colour(token), background) })))
    .filter(({ ratio }) => ratio < MIN_TEXT_CONTRAST);
  assert.deepEqual(failures, []);
  assert.ok(contrastRatio(colour('teal-bright'), colour('panel-bg')) >= MIN_UI_CONTRAST, 'the active slide indicator on the panel');
});

// --- toasts ----------------------------------------------------------------------------------------------------------------
// A toast's glass is tinted by what it says (green, red or orange) and what is behind it shows through a little, so its words are measured with
// white and with black behind the glass.
for (const mode of ['light', 'dark']) {
  test(`${mode}: the words on a tinted toast meet WCAG AA, whatever is behind the glass`, () => {
    const env = environment(mode);
    const colour = (token) => toColor(substituteVariables(`var(${token})`, env));
    const alpha = number(env.get('--erp-glass-solid-alpha'), String.raw`calc\(([\d.]+) \+`);
    const behind = [{ r: 255, g: 255, b: 255 }, { r: 0, g: 0, b: 0 }];

    const failures = ['success', 'danger', 'other']
      .flatMap((tone) =>
        behind.flatMap((under) => {
          const glass = mix(under, colour(`--erp-toast-${tone}-tint`), alpha);
          return ['--erp-color-text', `--erp-toast-${tone}-accent`].map((front) => ({ pair: `${front} on a ${tone} toast over ${toHex(under)}`, ratio: contrastRatio(colour(front), glass) }));
        }),
      )
      .filter(({ ratio }) => ratio < MIN_TEXT_CONTRAST);

    assert.deepEqual(failures, []);
  });
}
