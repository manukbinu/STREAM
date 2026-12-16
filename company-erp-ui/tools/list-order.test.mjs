// How every list screen opens (docs/adr/0062): the record that was made last first. A list screen is a feature file that calls `injectListQuery`; this reads them all, so a new
// list that forgets the rule fails here, and an exception has to be written down below, with the order it has instead.

import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative, resolve, sep } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const features = resolve(dirname(fileURLToPath(import.meta.url)), '../src/app/features');

/** The lists that do not open with `NEWEST_FIRST`, by their path under `features`, and what they open with and why. */
const OTHER = {
  // The number is the year and a running number taken in the transaction that saves the RFQ, so newest number first is newest RFQ first.
  'operations/rfqs/rfq-list.ts': "defaultSort: { by: 'number', direction: 'desc' }",
  // What a person looks for among the deleted records is what they have just deleted.
  'administration/deleted-records/deleted-record-list.ts': 'defaultSort: LAST_DELETED_FIRST',
};

function* walk(directory) {
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      // The UI kit's demonstration lists are not screens of the application.
      if (entry.name !== 'dev') {
        yield* walk(path);
      }
    } else if (entry.name.endsWith('.ts') && !entry.name.endsWith('.spec.ts')) {
      yield path;
    }
  }
}

const lists = [...walk(features)]
  .map((path) => ({ path: relative(features, path).split(sep).join('/'), text: readFileSync(path, 'utf8') }))
  .filter(({ text }) => text.includes('injectListQuery('));

test('the screens that are lists are found', () => {
  assert.ok(lists.length >= 19, `found only ${lists.length}`);
  for (const path of Object.keys(OTHER)) {
    assert.ok(
      lists.some((list) => list.path === path),
      `${path} is named as an exception but is not a list screen any more`,
    );
  }
});

test('every list screen opens with the record made last first, or has its order written down as an exception', () => {
  for (const { path, text } of lists) {
    const expected = OTHER[path] ?? 'defaultSort: NEWEST_FIRST';
    assert.ok(text.includes(expected), `${path} must open with \`${expected}\` (docs/adr/0062)`);
  }
});

test('every list screen can be sorted by when its records were made, so that a link can ask for the oldest first', () => {
  for (const { path, text } of lists) {
    if (path in OTHER) {
      continue;
    }

    const keys = /sortKeys: \[([^\]]*)\]/.exec(text);
    assert.ok(keys !== null && keys[1].includes("'createdAt'"), `${path} must have 'createdAt' among its sortKeys (docs/adr/0062)`);
  }
});
