// Regenerates the default brand and status tones in src/app/theme/tokens/_brand.scss from their seed colours, using the same
// maths the theme engine uses at run time (src/app/theme/color.ts).
//
//   node tools/derive-tones.mjs            print the tones map
//   node tools/derive-tones.mjs --write    rewrite _brand.scss in place
//
// Change a colour by editing its `seed:` in _brand.scss and running this with --write. tools/theme-tokens.test.mjs fails
// whenever the file and the maths disagree.

import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { SURFACE, TEXT_SURFACE, deriveBrandTones, parseHex } from '../src/app/theme/color.ts';

const brandFile = join(resolve(dirname(fileURLToPath(import.meta.url)), '..'), 'src/app/theme/tokens/_brand.scss');
const HUES = ['primary', 'secondary', 'accent', 'success', 'warning', 'danger', 'info'];

const source = readFileSync(brandFile, 'utf8');

function tonesFor(seed, mode) {
  const { fill, hover, active, on, text } = deriveBrandTones(parseHex(seed), SURFACE[mode], TEXT_SURFACE[mode]);
  return `(fill: ${fill}, hover: ${hover}, active: ${active}, on: ${on}, text: ${text})`;
}

const body = HUES.map((hue) => {
  const seed = new RegExp(`${hue}: \\(\\s*seed: (#[0-9a-f]{6})`, 'i').exec(source)?.[1];
  if (!seed) {
    throw new Error(`No seed for "${hue}" in ${brandFile}`);
  }

  return [`  ${hue}: (`, `    seed: ${seed},`, `    light: ${tonesFor(seed, 'light')},`, `    dark: ${tonesFor(seed, 'dark')},`, '  ),'].join('\n');
}).join('\n');

const map = `$tones: (\n${body}\n);\n`;

if (process.argv.includes('--write')) {
  const updated = source.replace(/\$tones: \([\s\S]*?\n\);\n/, map);
  writeFileSync(brandFile, updated);
  console.log(`Updated ${brandFile}`);
} else {
  process.stdout.write(map);
}
