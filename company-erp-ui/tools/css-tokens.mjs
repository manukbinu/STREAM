// A just-enough reader of the compiled design tokens, for the tests that audit them (theme-tokens.test.mjs, theme-palette.test.mjs).
//
// It compiles src/app/theme/_tokens.scss and answers, for a theme, what colour a token is once every var() is resolved, with the same rules a browser
// has: a custom property that is not defined falls back, and `color-mix(in srgb, ...)` mixes the way src/app/theme/color.ts does.

import assert from 'node:assert/strict';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import * as sass from 'sass';
import { mix, parseHex } from '../src/app/theme/color.ts';

export const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
export const sourceDir = join(root, 'src');
export const css = sass.compile(join(sourceDir, 'app/theme/_tokens.scss')).css;

export function parseDeclarations(body) {
  const declarations = new Map();
  for (const part of body.split(';')) {
    const colon = part.indexOf(':');
    if (colon > 0) {
      declarations.set(part.slice(0, colon).trim(), part.slice(colon + 1).trim());
    }
  }
  return declarations;
}

/** Flat list of `{ media, selectors, declarations }`; the compiled tokens only nest rules inside @media and @supports. */
export function parseRules(text) {
  const source = text.replace(/\/\*[\s\S]*?\*\//g, '');
  const rules = [];
  let position = 0;

  const readBlock = (media) => {
    while (position < source.length) {
      const open = source.indexOf('{', position);
      const close = source.indexOf('}', position);

      if (open === -1 || (close !== -1 && close < open)) {
        position = close === -1 ? source.length : close + 1;
        return;
      }

      const header = source.slice(position, open).trim();
      if (header.startsWith('@media') || header.startsWith('@supports')) {
        position = open + 1;
        readBlock(header);
        continue;
      }

      const end = source.indexOf('}', open);
      rules.push({
        media,
        selectors: header.split(',').map((selector) => selector.trim()),
        declarations: parseDeclarations(source.slice(open + 1, end)),
      });
      position = end + 1;
    }
  };

  readBlock('');
  return rules;
}

export const rules = parseRules(css);

/** The custom properties in force on an element in `mode`: :root's, overlaid by the dark theme's when asked for. */
export function environment(mode) {
  const env = new Map();
  const layer = (rule) => {
    for (const [name, value] of rule.declarations) {
      if (name.startsWith('--')) {
        env.set(name, value);
      }
    }
  };

  rules.filter((rule) => !rule.media && rule.selectors.includes(':root')).forEach(layer);
  if (mode === 'dark') {
    rules.filter((rule) => !rule.media && rule.selectors.includes('[data-theme=dark]')).forEach(layer);
  }
  return env;
}

/** The text between the parentheses of the call that opens at `start` (the index of its "("), and where it ends. */
export function readCall(text, start) {
  let depth = 0;
  for (let index = start; index < text.length; index++) {
    if (text[index] === '(') depth++;
    if (text[index] === ')' && --depth === 0) {
      return { inner: text.slice(start + 1, index), end: index + 1 };
    }
  }
  throw new Error(`unbalanced parentheses in: ${text}`);
}

export function splitTopLevel(text, separator = ',') {
  const parts = [];
  let depth = 0;
  let current = '';
  for (const character of text) {
    if (character === '(') depth++;
    if (character === ')') depth--;
    if (character === separator && depth === 0) {
      parts.push(current.trim());
      current = '';
    } else {
      current += character;
    }
  }
  parts.push(current.trim());
  return parts;
}

/** Replaces every var(--x, fallback) with what it resolves to. A name that is not defined falls back, as in a browser. */
export function substituteVariables(value, env) {
  let result = value;
  for (let index = result.indexOf('var('); index !== -1; index = result.indexOf('var(')) {
    const { inner, end } = readCall(result, index + 3);
    const [name, ...fallback] = splitTopLevel(inner);
    const replacement = env.has(name)
      ? substituteVariables(env.get(name), env)
      : fallback.length > 0
        ? substituteVariables(fallback.join(','), env)
        : assert.fail(`${name} is used but not defined`);
    result = result.slice(0, index) + replacement + result.slice(end);
  }
  return result;
}

/** A resolved colour expression as an Rgb: `#hex` or `color-mix(in srgb, a p%, b p%)`. */
export function toColor(expression) {
  const text = expression.trim();
  const hex = parseHex(text);
  if (hex) {
    return hex;
  }

  assert.ok(text.startsWith('color-mix('), `cannot evaluate colour: ${text}`);
  const { inner } = readCall(text, 'color-mix'.length);
  const [space, first, second] = splitTopLevel(inner);
  assert.equal(space, 'in srgb', 'only srgb mixing is audited; it is what color.ts implements');

  const part = (argument) => {
    const match = /^(.*?)(?:\s+(\d+(?:\.\d+)?)%)?$/.exec(argument);
    return { color: toColor(match[1]), percent: match[2] === undefined ? undefined : Number(match[2]) };
  };
  const a = part(first);
  const b = part(second);
  const percentB = b.percent ?? (a.percent === undefined ? 50 : 100 - a.percent);
  return mix(a.color, b.color, percentB / 100);
}

export const colorOf = (mode, token) => toColor(substituteVariables(`var(--erp-color-${token})`, environment(mode)));

