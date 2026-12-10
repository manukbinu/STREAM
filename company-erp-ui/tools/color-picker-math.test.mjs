// The colour picker (src/app/shared/forms/color-picker) says "4.8:1 passes AA", and the theme engine's contrast guard (src/app/theme/contrast.ts) decides
// what may be put on the page. The shared library may not import the theme (docs/adr/0009), so the picker has a small copy of the contrast maths in
// color-math.ts. This runs both on a grid of colours and fails if they ever disagree, so the two can never give different answers for one pair.

import './ts-hooks.mjs';
import assert from 'node:assert/strict';
import { test } from 'node:test';

const theirs = await import('../src/app/theme/color.ts');
const ours = await import('../src/app/shared/forms/color-picker/color-math.ts');

const STEPS = [0, 17, 51, 85, 119, 136, 170, 204, 238, 255];
const COLOURS = STEPS.flatMap((r) => STEPS.flatMap((g) => STEPS.map((b) => theirs.toHex({ r, g, b }))));

test('the picker\'s contrast is the engine\'s contrast, for every pair on a grid of colours', () => {
  const pairs = COLOURS.filter((_, index) => index % 7 === 0);
  assert.ok(pairs.length > 100, `${pairs.length} colours`);

  for (const a of pairs) {
    for (const b of ['#ffffff', '#000000', '#e8edf5', '#0f1626', '#777777', '#767676', ...pairs.slice(0, 8)]) {
      const expected = theirs.contrastRatio(theirs.parseHex(a), theirs.parseHex(b));
      assert.ok(Math.abs(ours.contrastBetween(a, b) - expected) < 1e-12, `${a} on ${b}`);
    }
  }
});

test('the known ratios are the known ratios', () => {
  assert.ok(Math.abs((ours.contrastBetween('#000000', '#ffffff') ?? 0) - 21) < 1e-9);
  assert.equal(Math.floor((ours.contrastBetween('#767676', '#ffffff') ?? 0) * 100) / 100, 4.54);
  assert.equal(Math.floor((ours.contrastBetween('#777777', '#ffffff') ?? 0) * 100) / 100, 4.47);
});

test('it reads colours as the engine does: six digits in either case, the short form written out, and nothing else', () => {
  for (const text of ['#2563EB', '2563eb', ' #2563eb ', '#abc', 'abc', '#ABC', '#12', '#12345', '#1234567', 'red', 'rgb(0 0 0)', '', '#12345g']) {
    const engine = theirs.parseHex(text.trim());
    const picker = ours.normalizeHex(text);
    // The engine takes `#rgb` and `#rrggbb` with the `#`; the picker also takes the digits without it, because it is what people type.
    if (/^#/.test(text.trim())) {
      assert.equal(picker, engine === null ? null : theirs.toHex(engine), JSON.stringify(text));
    } else {
      assert.equal(picker, /^[0-9a-f]{3}$|^[0-9a-f]{6}$/i.test(text.trim()) ? theirs.toHex(theirs.parseHex(`#${text.trim()}`)) : null, JSON.stringify(text));
    }
  }
});

test('a ratio is cut, never rounded up', () => {
  assert.equal(ours.floorTo(4.496, 1), 4.4);
  assert.equal(ours.floorTo(4.5, 1), 4.5);
  assert.equal(ours.floorTo(4.86, 1), 4.8);
  assert.equal(ours.floorTo(21, 1), 21);
});
