// Proves the style rules: outside src/app/theme and src/app/shared, styles may only use design tokens.

import assert from 'node:assert/strict';
import { dirname, join, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import stylelint from 'stylelint';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const configFile = join(root, '.stylelintrc.json');

async function lint(code, relativePath) {
  const { results } = await stylelint.lint({ code, codeFilename: join(root, relativePath), configFile });
  return results[0].warnings;
}

const FEATURE = 'src/app/features/example/example.scss';

const rejectedInFeatures = [
  ['a hex colour', 'a { color: #ff0000; }'],
  ['a named colour', 'a { color: red; }'],
  ['rgb()', 'a { background: rgb(0 0 0); }'],
  ['hsl()', 'a { background: hsl(120 50% 50%); }'],
  ['a literal font size', 'a { font-size: 14px; }'],
  ['a literal line height', 'a { line-height: 20px; }'],
  ['a literal font family', "a { font-family: 'Comic Sans MS'; }"],
  ['a literal shadow', 'a { box-shadow: 0 1px 2px black; }'],
  ['a literal z-index', 'a { z-index: 10; }'],
  ['a literal radius', 'a { border-radius: 8px; }'],
  ['a literal radius beside a token', 'a { border-radius: 0 0 4px var(--erp-radius-md); }'],
  ['a literal blur', 'a { backdrop-filter: blur(12px); }'],
  ['a literal prefixed blur', 'a { -webkit-backdrop-filter: blur(12px); }'],
  ['a literal filter', 'a { filter: saturate(140%); }'],
  ['a literal transition time', 'a { transition: opacity 200ms ease; }'],
  ['a literal animation time', 'a { animation: spin 1.6s linear infinite; }'],
  ['a literal transition duration', 'a { transition-duration: 0.2s; }'],
];

for (const [name, code] of rejectedInFeatures) {
  test(`${name} is rejected in a feature stylesheet`, async () => {
    const warnings = await lint(code, FEATURE);
    assert.ok(warnings.length > 0, `expected a warning for: ${code}`);
  });
}

test('design tokens are accepted', async () => {
  const code = [
    'a {',
    '  color: var(--erp-color-text);',
    '  background: var(--erp-color-surface);',
    '  font-size: var(--erp-font-size-lg);',
    '  font-family: var(--erp-font-family);',
    '  box-shadow: var(--erp-shadow-1);',
    '  z-index: var(--erp-z-dialog);',
    '  border-radius: 0 0 var(--erp-radius-md) var(--erp-radius-md);',
    '  backdrop-filter: var(--erp-glass-backdrop);',
    '  -webkit-backdrop-filter: var(--erp-glass-backdrop);',
    '  transition: opacity var(--erp-duration-fast) var(--erp-easing), transform var(--erp-duration-base);',
    '  animation: turn var(--erp-spinner-duration) linear infinite;',
    '  border: 1px solid transparent;',
    '  padding: 0;',
    '}',
  ].join('\n');

  assert.deepEqual(await lint(code, FEATURE), []);
});

test('literals are allowed in the theme, where the tokens are defined', async () => {
  const warnings = await lint('a { color: #ff0000; font-size: 14px; box-shadow: 0 1px 2px black; z-index: 10; border-radius: 8px; backdrop-filter: blur(12px); transition: opacity 200ms; }', 'src/app/theme/_tokens.scss');
  assert.deepEqual(warnings, []);
});

// The shared library is held to the same rule as every feature: a component reads tokens and never contains a literal, so a
// theme change can never miss it.
for (const [name, code] of rejectedInFeatures) {
  test(`${name} is rejected in a shared component stylesheet too`, async () => {
    const warnings = await lint(code, 'src/app/shared/components/button/button.scss');
    assert.ok(warnings.length > 0, `expected a warning for: ${code}`);
  });
}

test('what a component legitimately needs is accepted in the shared library', async () => {
  const code = [
    'a {',
    '  color: var(--erp-color-text);',
    '  background: transparent;',
    '  border: 1px solid currentcolor;',
    '  line-height: var(--erp-line-height-none);',
    '  font-size: inherit;',
    '  z-index: auto;',
    '  box-shadow: none;',
    '}',
    '@media (forced-colors: active) { a { color: graytext; } }',
  ].join('\n');

  assert.deepEqual(await lint(code, 'src/app/shared/components/button/button.scss'), []);
});
