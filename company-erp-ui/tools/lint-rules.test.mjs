// Proves the "shared components only" ESLint rules from eslint.config.js: a feature that builds its own button, reaches for
// the CDK or deep-imports the library fails lint, while the shared library itself is allowed to.

import assert from 'node:assert/strict';
import { dirname, join, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { ESLint } from 'eslint';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const eslint = new ESLint({ cwd: root });

async function lint(code, relativePath) {
  const [result] = await eslint.lintText(code, { filePath: join(root, relativePath) });
  return result.messages;
}

const ruleIds = (messages) => messages.map((message) => message.ruleId);

const FEATURE_TEMPLATE = 'src/app/features/example/example.html';
const SHARED_TEMPLATE = 'src/app/shared/components/button/button.html';

for (const [tag, markup] of [
  ['button', '<button type="button">Save</button>'],
  ['input', '<input type="text" />'],
  ['select', '<select></select>'],
  ['textarea', '<textarea></textarea>'],
  ['table', '<table></table>'],
  ['dialog', '<dialog open></dialog>'],
]) {
  test(`<${tag}> is rejected in a feature template`, async () => {
    const messages = await lint(markup, FEATURE_TEMPLATE);
    assert.ok(ruleIds(messages).includes('erp/no-native-controls'), JSON.stringify(messages));
  });
}

test('the message names the shared component to use instead', async () => {
  const [message] = (await lint('<button type="button">Save</button>', FEATURE_TEMPLATE)).filter(
    (m) => m.ruleId === 'erp/no-native-controls',
  );
  assert.match(message.message, /erp-save-button/);
  assert.match(message.message, /@erp\/ui/);
});

test('native controls are allowed inside the shared library', async () => {
  const messages = await lint('<button type="button"><ng-content /></button>', SHARED_TEMPLATE);
  assert.ok(!ruleIds(messages).includes('erp/no-native-controls'), JSON.stringify(messages));
});

test('a native control hidden in an inline template is caught too', async () => {
  const code = [
    "import { Component } from '@angular/core';",
    "@Component({ selector: 'erp-example', template: '<button type=\"button\">x</button>' })",
    'export class Example {}',
    '',
  ].join('\n');

  const messages = await lint(code, 'src/app/features/example/example.ts');
  assert.ok(ruleIds(messages).includes('erp/no-native-controls'), JSON.stringify(messages));
});

test('a custom element is fine', async () => {
  const messages = await lint('<erp-save-button></erp-save-button>', FEATURE_TEMPLATE);
  assert.ok(!ruleIds(messages).includes('erp/no-native-controls'), JSON.stringify(messages));
});

test('a static style attribute is rejected, a dynamic style binding is allowed', async () => {
  const rejected = await lint('<div style="color: red"></div>', FEATURE_TEMPLATE);
  assert.ok(ruleIds(rejected).includes('@angular-eslint/template/no-inline-styles'), JSON.stringify(rejected));

  const allowed = await lint('<div [style.width.px]="width"></div>', FEATURE_TEMPLATE);
  assert.ok(!ruleIds(allowed).includes('@angular-eslint/template/no-inline-styles'), JSON.stringify(allowed));
});

for (const specifier of ['@angular/cdk/overlay', '@angular/aria/menu', '@lucide/angular']) {
  test(`importing '${specifier}' is rejected in a feature`, async () => {
    const messages = await lint(`import * as lib from '${specifier}';\nexport const x = lib;\n`, 'src/app/features/example/example.ts');
    assert.ok(ruleIds(messages).includes('no-restricted-imports'), JSON.stringify(messages));
  });
}

test('the shared library may import the CDK', async () => {
  const messages = await lint(
    "import * as overlay from '@angular/cdk/overlay';\nexport const x = overlay;\n",
    'src/app/shared/components/dialog/dialog.ts',
  );
  assert.ok(!ruleIds(messages).includes('no-restricted-imports'), JSON.stringify(messages));
});

test('a feature may not deep-import the library folders', async () => {
  const messages = await lint(
    "import { Button } from '../../shared/components/button/button';\nexport const x = Button;\n",
    'src/app/features/example/example.ts',
  );
  assert.ok(ruleIds(messages).includes('no-restricted-imports'), JSON.stringify(messages));
});

test('the library may not depend on application code', async () => {
  const messages = await lint(
    "import { AuthService } from '../../core/authentication/auth';\nexport const x = AuthService;\n",
    'src/app/shared/components/button/button.ts',
  );
  assert.ok(ruleIds(messages).includes('no-restricted-imports'), JSON.stringify(messages));
});

test('the library may import Angular itself (a glob for "core" once matched @angular/core)', async () => {
  const messages = await lint(
    "import { Component } from '@angular/core';\nimport { TestBed } from '@angular/core/testing';\nexport const x = [Component, TestBed];\n",
    'src/app/shared/components/button/button.ts',
  );
  assert.ok(!ruleIds(messages).includes('no-restricted-imports'), JSON.stringify(messages));
});

for (const [specifier, what] of [
  ['@erp/core', 'the application core'],
  ['@erp/layout', 'the layout'],
  ['@erp/theme', 'the theme engine'],
  ['@erp/ui', 'itself through its public alias'],
  ['../../features/system-status/system-status', 'a feature'],
  ['../layout/shell', 'the layout'],
]) {
  test(`the library may not import ${what} ('${specifier}')`, async () => {
    const messages = await lint(`import * as x from '${specifier}';\nexport const y = x;\n`, 'src/app/shared/components/button/button.ts');
    assert.ok(ruleIds(messages).includes('no-restricted-imports'), JSON.stringify(messages));
  });
}

test('the library may import its own folders with relative paths', async () => {
  const messages = await lint(
    "import { Icon } from '../icon/icon';\nimport { UI_TEXT } from '../../ui-text';\nexport const x = [Icon, UI_TEXT];\n",
    'src/app/shared/components/button/button.ts',
  );
  assert.ok(!ruleIds(messages).includes('no-restricted-imports'), JSON.stringify(messages));
});

// --- Modal-first records (docs/adr/0015) -------------------------------------------------------------------------------------

const FEATURE_ROUTES = 'src/app/features/example/example.routes.ts';
const route = (path) =>
  `import { Routes } from '@angular/router';\nexport const routes: Routes = [{ path: '${path}', loadComponent: () => import('./example') }];\n`;

for (const path of ['new', 'companies/new', 'create', 'add', ':id/edit', 'companies/:id/Edit']) {
  test(`a feature route '${path}' is rejected: records open in the shared modal`, async () => {
    const messages = await lint(route(path), FEATURE_ROUTES);
    assert.ok(ruleIds(messages).includes('erp/no-record-form-routes'), JSON.stringify(messages));
  });
}

for (const path of ['', 'companies', 'companies/:id', 'news', 'editions', 'address-book']) {
  test(`a feature route '${path}' is fine`, async () => {
    const messages = await lint(route(path), FEATURE_ROUTES);
    assert.ok(!ruleIds(messages).includes('erp/no-record-form-routes'), JSON.stringify(messages));
  });
}

test('the route message points to the record modal', async () => {
  const [message] = (await lint(route('new'), FEATURE_ROUTES)).filter((m) => m.ruleId === 'erp/no-record-form-routes');
  assert.match(message.message, /defineRecordModal/);
});

test("an object that only happens to have a 'path' is not a route", async () => {
  const messages = await lint("export const file = { path: 'uploads/new', size: 1 };\n", 'src/app/features/example/example.ts');
  assert.ok(!ruleIds(messages).includes('erp/no-record-form-routes'), JSON.stringify(messages));
});
