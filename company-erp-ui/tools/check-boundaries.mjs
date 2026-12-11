// Import boundaries between the top-level areas of src/app. ESLint cannot express "feature A must not reach into
// feature B", so this resolves every import and checks it against the table below.
//
//   shared   -> shared only                      (the component library knows nothing about the application)
//   theme    -> theme only
//   core     -> core, shared
//   layout   -> layout, core, shared, theme
//   features -> own feature, core, shared, layout, theme   (never another feature)
//   app root -> anything                          (routes lazy-load features)
//
// Everything outside shared/ must import the library through the @erp/ui alias, never through its folders.

import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const ALIASES = { '@erp/ui': 'shared', '@erp/ui/tokens': 'shared', '@erp/core': 'core', '@erp/core/records': 'core', '@erp/layout': 'layout', '@erp/theme': 'theme' };

const MAY_IMPORT = {
  shared: ['shared'],
  theme: ['theme'],
  core: ['core', 'shared'],
  layout: ['layout', 'core', 'shared', 'theme'],
  features: ['features', 'core', 'shared', 'layout', 'theme'],
};

const IMPORT_PATTERN =
  /(?:import|export)\s[^'"]*?from\s*['"]([^'"]+)['"]|import\s*['"]([^'"]+)['"]|import\(\s*['"]([^'"]+)['"]\s*\)/g;

function* walk(directory) {
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      yield* walk(path);
    } else if (entry.name.endsWith('.ts')) {
      yield path;
    }
  }
}

function classify(appDir, absolutePath) {
  const segments = relative(appDir, absolutePath).split(sep);
  const area = Object.hasOwn(MAY_IMPORT, segments[0]) ? segments[0] : 'app';
  return { area, feature: area === 'features' ? segments[1] : undefined };
}

function resolveTarget(appDir, importer, specifier) {
  if (Object.hasOwn(ALIASES, specifier)) {
    return { area: ALIASES[specifier], viaAlias: true };
  }

  if (!specifier.startsWith('.')) {
    return null; // a package
  }

  const absolute = resolve(dirname(importer), specifier);
  if (relative(appDir, absolute).startsWith('..')) {
    return null; // outside src/app
  }

  return { ...classify(appDir, absolute), viaAlias: false };
}

/** @returns {string[]} one message per violation; empty when the boundaries hold */
export function checkBoundaries(appDir) {
  const violations = [];

  for (const file of walk(appDir)) {
    const from = classify(appDir, file);
    const source = readFileSync(file, 'utf8');

    for (const match of source.matchAll(IMPORT_PATTERN)) {
      const specifier = match[1] ?? match[2] ?? match[3];
      const target = resolveTarget(appDir, file, specifier);
      if (!target) {
        continue;
      }

      const where = `${relative(appDir, file)}: '${specifier}'`;

      if (target.area === 'shared' && !target.viaAlias && from.area !== 'shared') {
        violations.push(`${where} reaches into the shared library; import it from '@erp/ui'.`);
      } else if (Object.hasOwn(MAY_IMPORT, from.area) && !MAY_IMPORT[from.area].includes(target.area)) {
        violations.push(`${where} is not allowed: ${from.area} must not import ${target.area}.`);
      } else if (from.area === 'features' && target.area === 'features' && target.feature !== from.feature) {
        violations.push(`${where} is not allowed: feature '${from.feature}' must not import feature '${target.feature}'.`);
      }
    }
  }

  return violations;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const appDir = resolve(dirname(fileURLToPath(import.meta.url)), '..', 'src', 'app');
  const violations = checkBoundaries(appDir);

  if (violations.length > 0) {
    console.error(`Import boundary violations (${violations.length}):\n  ${violations.join('\n  ')}`);
    process.exit(1);
  }

  console.log('Import boundaries: OK');
}
