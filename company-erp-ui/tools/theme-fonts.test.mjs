// The five bundled fonts are self-hosted variable fonts that are loaded on demand: never in the initial bundle, and only when one is chosen. Three
// places have to agree for that to work, and none of them can see the others: the table in src/app/theme/appearance.ts (which stylesheet a family needs,
// and what its face is called), angular.json (which builds those stylesheets as files of their own that no page links) and the tokens
// (tokens/_options.scss, which says what `data-font` puts first in the font stack). This checks that they do, against the packages themselves.

import './ts-hooks.mjs';
import assert from 'node:assert/strict';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { join, relative } from 'node:path';
import { test } from 'node:test';
import { root } from './css-tokens.mjs';

const { FONT_FACES, FONT_FAMILIES } = await import('../src/app/theme/appearance.ts');

const read = (path) => readFileSync(join(root, path), 'utf8');
const angular = JSON.parse(read('angular.json'));
const manifest = JSON.parse(read('package.json'));
const styles = angular.projects['company-erp-ui'].architect.build.options.styles;
const bundled = FONT_FAMILIES.filter((family) => family !== 'system');

/** The package that has a family: `@fontsource-variable/<id>`. */
const packageOf = (family) => `@fontsource-variable/${family}`;

test('the system font needs no files, and every other family has a stylesheet and a face', () => {
  assert.equal(FONT_FACES.system.stylesheet, null);
  assert.equal(FONT_FACES.system.face, null);
  for (const family of bundled) {
    assert.match(FONT_FACES[family].stylesheet, new RegExp(`^font-${family}\\.css$`));
    assert.ok(FONT_FACES[family].face);
  }
});

test('every bundled family is a dependency of the application, and its package says what the table says', () => {
  for (const family of bundled) {
    const name = packageOf(family);
    assert.ok(manifest.dependencies[name], `${name} must be in dependencies (the files ship with the application)`);

    const css = read(`node_modules/${name}/index.css`);
    const faces = new Set([...css.matchAll(/font-family:\s*'([^']+)'/g)].map((match) => match[1]));
    assert.deepEqual([...faces], [FONT_FACES[family].face], `${name} declares the face the table names`);
    // A variable font: one file for a whole range of weights, which has to reach from regular to bold (the interface uses 400 to 700).
    for (const [, lowest, highest] of css.matchAll(/font-weight:\s*(\d{3,4}) (\d{3,4})/g)) {
      assert.ok(Number(lowest) <= 400 && Number(highest) >= 700, `${name} covers the weights the interface uses (${lowest} to ${highest})`);
    }
    assert.match(css, /format\('woff2-variations'\)/, `${name} is a variable font`);
    assert.equal(JSON.parse(read(`node_modules/${name}/package.json`)).license, 'OFL-1.1');
  }
});

test('angular.json builds each family as a stylesheet of its own that is not linked from any page', () => {
  for (const family of bundled) {
    const entry = styles.find((style) => typeof style === 'object' && style.bundleName === `font-${family}`);

    assert.ok(entry, `no lazy style for ${family}`);
    assert.equal(entry.input, `node_modules/${packageOf(family)}/index.css`);
    assert.equal(entry.inject, false, `${family} must not be injected into index.html`);
    assert.equal(`${entry.bundleName}.css`, FONT_FACES[family].stylesheet);
  }

  // The one style that is injected is the application's own, which names no font file.
  const injected = styles.filter((style) => typeof style === 'string' || style.inject !== false);
  assert.deepEqual(injected, ['src/styles.scss']);
});

test('nothing the first load imports brings a font file in', () => {
  for (const file of ['src/styles.scss', 'src/index.html', 'src/main.ts', 'src/app/app.ts', 'src/app/app.config.ts', 'src/app/app.routes.ts']) {
    assert.ok(!/fontsource/.test(read(file)), `${file} must not name a font package`);
  }

  const walk = (directory) =>
    readdirSync(join(root, directory), { withFileTypes: true }).flatMap((entry) => {
      const path = join(directory, entry.name);
      return entry.isDirectory() ? walk(path) : [path];
    });
  const offenders = walk('src').filter((path) => /\.(ts|scss|html)$/.test(path) && /@fontsource/.test(read(path)));
  assert.deepEqual(offenders.map((path) => relative('.', path)), []);
});

test('the tokens put each family first in the stack, by the name its package declares', () => {
  const options = read('src/app/theme/tokens/_options.scss');

  for (const family of bundled) {
    const rule = new RegExp(`\\[data-font='${family}'\\]\\s*\\{\\s*--erp-font-family:\\s*'${FONT_FACES[family].face}',\\s*var\\(--erp-font-family-system\\);`);
    assert.match(options, rule, family);
  }
  assert.ok(!/\[data-font='system'\]/.test(options), 'the system font is what the stack already is');
});

test('the files the stylesheets name are in the packages', () => {
  for (const family of bundled) {
    const name = packageOf(family);
    const css = read(`node_modules/${name}/index.css`);
    const files = [...css.matchAll(/url\(\.\/(files\/[^)]+)\)/g)].map((match) => match[1]);

    assert.ok(files.length > 0, name);
    for (const file of files) {
      assert.ok(existsSync(join(root, `node_modules/${name}/${file}`)), `${name}/${file}`);
    }
  }
});
