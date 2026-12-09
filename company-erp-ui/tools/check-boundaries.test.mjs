import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { checkBoundaries } from './check-boundaries.mjs';

const appDir = mkdtempSync(join(tmpdir(), 'erp-boundaries-'));
after(() => rmSync(appDir, { recursive: true, force: true }));

function write(relativePath, content) {
  const path = join(appDir, relativePath);
  mkdirSync(dirname(path), { recursive: true });
  writeFileSync(path, content);
}

// One file per rule, plus a few that must pass.
write('shared/uses-core.ts', "import { x } from '../core/auth';");
write('core/uses-feature.ts', "import { x } from '../features/one/page';");
write('layout/lazy-loads-feature.ts', "const page = () => import('../features/one/page');");
write('features/one/uses-other-feature.ts', "import { x } from '../two/page';");
write('features/one/deep-imports-library.ts', "import { Button } from '../../shared/components/button';");
write('features/two/page.ts', "import { Button } from '@erp/ui';\nimport { Auth } from '@erp/core';");
write('features/one/page.ts', "import { helper } from './helper';\nimport { Component } from '@angular/core';");
write('features/one/helper.ts', 'export const helper = 1;');
write('core/uses-library.ts', "import { Button } from '@erp/ui';");
write('app.routes.ts', "export const routes = [{ loadComponent: () => import('./features/one/page') }];");

const violations = checkBoundaries(appDir);
const mentions = (file, text) => violations.some((violation) => violation.includes(file) && violation.includes(text));

test('the shared library may not import core', () => {
  assert.ok(mentions('uses-core.ts', 'shared must not import core'), violations.join('\n'));
});

test('core may not import a feature', () => {
  assert.ok(mentions('uses-feature.ts', 'core must not import features'), violations.join('\n'));
});

test('the layout may not lazy-load a feature (dynamic import is checked too)', () => {
  assert.ok(mentions('lazy-loads-feature.ts', 'layout must not import features'), violations.join('\n'));
});

test("a feature may not import another feature's code", () => {
  assert.ok(mentions('uses-other-feature.ts', "feature 'one' must not import feature 'two'"), violations.join('\n'));
});

test('library code must be imported through @erp/ui, not its folders', () => {
  assert.ok(mentions('deep-imports-library.ts', "import it from '@erp/ui'"), violations.join('\n'));
});

test('legitimate imports are not flagged', () => {
  assert.equal(violations.length, 5, violations.join('\n'));
  assert.ok(!violations.some((violation) => violation.includes('app.routes.ts')));
  assert.ok(!violations.some((violation) => violation.includes('uses-library.ts')));
});

test('the real application respects the boundaries', () => {
  const realApp = resolve(dirname(fileURLToPath(import.meta.url)), '..', 'src', 'app');
  assert.deepEqual(checkBoundaries(realApp), []);
});
