// @ts-check
const eslint = require('@eslint/js');
const { defineConfig } = require('eslint/config');
const tseslint = require('typescript-eslint');
const angular = require('angular-eslint');
const erp = require('./tools/eslint/erp-plugin.cjs');

/**
 * "Shared components only" (see CLAUDE.md). Everything reusable lives in src/app/shared and is imported from @erp/ui.
 * Outside that folder a feature may not reach for the building blocks the library is made of.
 */
const outsideTheLibrary = [
  {
    group: ['@angular/cdk', '@angular/cdk/*', '@angular/aria', '@angular/aria/*'],
    message:
      'CDK and Aria are internal to the shared library. Use an erp-* component from @erp/ui, or add one to src/app/shared.',
  },
  {
    group: ['@lucide/angular', '@lucide/*'],
    message: 'Icons are internal to the shared library. Use <erp-icon>.',
  },
  {
    group: ['**/shared', '**/shared/**'],
    message: 'Import shared code from @erp/ui only, never from the library folders.',
  },
];

/**
 * The library must not depend on application code; it receives what it needs through injection tokens. The relative-path
 * pattern is a regular expression on purpose: a glob such as `**\/core` would also match `@angular/core`.
 */
const insideTheLibrary = [
  {
    regex: '^\\.\\.?/(.*/)?(core|layout|features)(/|$)',
    message:
      'The shared library must not depend on application code (core, layout, features). Receive what you need through an injection token.',
  },
  {
    group: ['@erp/core', '@erp/core/*', '@erp/layout', '@erp/theme', '@erp/ui', '@erp/ui/*'],
    message:
      'The shared library must not depend on application code or the theme engine, nor import itself through @erp/ui. Components read design tokens (CSS) and receive anything else through an injection token.',
  },
];

module.exports = defineConfig([
  { ignores: ['.angular/**', 'dist/**', 'coverage/**', 'node_modules/**'] },
  {
    files: ['**/*.ts'],
    extends: [
      eslint.configs.recommended,
      tseslint.configs.recommended,
      tseslint.configs.stylistic,
      angular.configs.tsRecommended,
    ],
    processor: angular.processInlineTemplates,
    rules: {
      '@angular-eslint/directive-selector': [
        'error',
        {
          type: 'attribute',
          prefix: 'erp',
          style: 'camelCase',
        },
      ],
      '@angular-eslint/component-selector': [
        'error',
        {
          type: 'element',
          prefix: 'erp',
          style: 'kebab-case',
        },
      ],
    },
  },
  {
    files: ['**/*.html'],
    extends: [angular.configs.templateRecommended, angular.configs.templateAccessibility],
    rules: {},
  },

  // --- Shared components only -------------------------------------------------------------------------------------
  {
    files: ['src/app/**/*.ts'],
    ignores: ['src/app/shared/**'],
    plugins: { erp },
    rules: {
      'no-restricted-imports': ['error', { patterns: outsideTheLibrary }],
      // Modal-first records (docs/adr/0015): no create or edit pages.
      'erp/no-record-form-routes': 'error',
    },
  },
  {
    files: ['src/app/shared/**/*.ts'],
    rules: { 'no-restricted-imports': ['error', { patterns: insideTheLibrary }] },
  },
  {
    // Templates (including inline templates in .ts files, which the processor exposes as virtual .html files).
    files: ['src/app/**/*.html'],
    ignores: ['src/app/shared/**'],
    plugins: { erp },
    rules: {
      'erp/no-native-controls': 'error',
      '@angular-eslint/template/no-inline-styles': ['error', { allowNgStyle: false, allowBindToStyle: 'dynamic' }],
    },
  },
]);
