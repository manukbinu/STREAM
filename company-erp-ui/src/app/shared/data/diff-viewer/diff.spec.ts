import { DEFAULT_MAX_ENTRIES, diffValues, flatten, pathOf, type DiffEntry } from './diff';

/** The paths of a result with what became of each, which is the shape every test below wants to read. */
const summary = (entries: readonly DiffEntry[]) => entries.map((entry) => `${entry.path}:${entry.kind}`);

describe('flatten', () => {
  it('gives each property of an object as a leaf, in the order the object has them', () => {
    const leaves = flatten({ name: 'Ada', age: 36, active: true });

    expect([...leaves.keys()]).toEqual(['name', 'age', 'active']);
    expect(leaves.get('name')?.leaf).toEqual({ type: 'text', value: 'Ada' });
    expect(leaves.get('age')?.leaf).toEqual({ type: 'number', value: 36 });
    expect(leaves.get('active')?.leaf).toEqual({ type: 'boolean', value: true });
  });

  it('writes a nested object as dotted paths and keeps the parts of each path', () => {
    const leaves = flatten({ address: { city: 'Dubai', geo: { lat: 25 } } });

    expect([...leaves.keys()]).toEqual(['address.city', 'address.geo.lat']);
    expect(leaves.get('address.geo.lat')?.segments).toEqual(['address', 'geo', 'lat']);
  });

  it('writes an array by position, from 0, and an array of objects as paths through them', () => {
    const leaves = flatten({ roleIds: [3, 5], lines: [{ quantity: 2 }, { quantity: 9 }] });

    expect([...leaves.keys()]).toEqual(['roleIds.0', 'roleIds.1', 'lines.0.quantity', 'lines.1.quantity']);
    expect(leaves.get('lines.1.quantity')?.segments).toEqual(['lines', 1, 'quantity']);
  });

  it('knows nothing from the empty list and the empty object, which are leaves of their own and are not nothing', () => {
    const leaves = flatten({ nothing: null, emptyList: [], emptyObject: {} });

    expect(leaves.get('nothing')?.leaf).toEqual({ type: 'null', value: null });
    expect(leaves.get('emptyList')?.leaf).toEqual({ type: 'list', value: null });
    expect(leaves.get('emptyObject')?.leaf).toEqual({ type: 'object', value: null });
  });

  it('leaves out a property that is undefined: it is not there', () => {
    expect([...flatten({ present: 1, absent: undefined }).keys()]).toEqual(['present']);
  });

  it('has no leaves for no value at all', () => {
    expect(flatten(null).size).toBe(0);
    expect(flatten(undefined).size).toBe(0);
  });

  it('takes a value that is not an object for one leaf called `value`', () => {
    expect([...flatten('plain').entries()].map(([path, found]) => [path, found.leaf])).toEqual([['value', { type: 'text', value: 'plain' }]]);
    expect(pathOf([])).toBe('value');
  });

  it('shows what is deeper than the limit as one leaf of text, which is its JSON', () => {
    const leaves = flatten({ a: { b: { c: { d: 1 } } } }, 2);

    expect([...leaves.keys()]).toEqual(['a.b']);
    expect(leaves.get('a.b')?.leaf).toEqual({ type: 'text', value: '{"c":{"d":1}}' });
  });

  it('does the same for an array that is deeper than the limit', () => {
    expect(flatten({ a: [1, 2] }, 1).get('a')?.leaf).toEqual({ type: 'text', value: '[1,2]' });
  });

  it('takes what JSON cannot say for the text it would be, and a number that is not one for text too', () => {
    const leaves = flatten({ big: 12n, notANumber: Number.NaN });

    expect(leaves.get('big')?.leaf).toEqual({ type: 'text', value: '12' });
    expect(leaves.get('notANumber')?.leaf).toEqual({ type: 'text', value: 'NaN' });
  });
});

describe('diffValues', () => {
  describe('what became of each property', () => {
    it('says changed for a value that is another, added for one that was not there and removed for one that is gone', () => {
      const { entries } = diffValues({ name: 'Ada', gone: 1 }, { name: 'Grace', arrived: 2 });

      expect(summary(entries)).toEqual(['name:changed', 'gone:removed', 'arrived:added']);
      expect(entries[0]).toMatchObject({ before: { type: 'text', value: 'Ada' }, after: { type: 'text', value: 'Grace' } });
      expect(entries[1]).toMatchObject({ before: { type: 'number', value: 1 }, after: null });
      expect(entries[2]).toMatchObject({ before: null, after: { type: 'number', value: 2 } });
    });

    it('is all added for a record that was created, and all removed for one that was deleted', () => {
      expect(summary(diffValues(null, { code: 'NWT', name: 'Northwind' }).entries)).toEqual(['code:added', 'name:added']);
      expect(summary(diffValues({ code: 'NWT', name: 'Northwind' }, null).entries)).toEqual(['code:removed', 'name:removed']);
    });

    it('has nothing when there are no values on either side, and an empty object or list says no more than none', () => {
      expect(diffValues(null, null)).toEqual({ entries: [], unchangedCount: 0, omitted: 0 });
      expect(diffValues(undefined, {})).toEqual({ entries: [], unchangedCount: 0, omitted: 0 });
      expect(diffValues([], null).entries).toEqual([]);
    });

    it('matches the properties of the two sides by path, so a nested property that was added is one line and not the whole object', () => {
      const { entries } = diffValues({ address: { city: 'Dubai' } }, { address: { city: 'Dubai', zip: '00000' } }, { hideUnchanged: false });

      expect(summary(entries)).toEqual(['address.city:unchanged', 'address.zip:added']);
    });

    it('goes through arrays by position: a role added to the end is one line, and one taken from the front moves the rest', () => {
      expect(summary(diffValues({ roleIds: [3] }, { roleIds: [3, 5] }).entries)).toEqual(['roleIds.1:added']);
      expect(summary(diffValues({ roleIds: [3, 5] }, { roleIds: [5] }).entries)).toEqual(['roleIds.0:changed', 'roleIds.1:removed']);
    });

    it('tells a nested value that became another kind of thing, as a removed leaf and the leaves that took its place', () => {
      const { entries } = diffValues({ address: null }, { address: { city: 'Dubai' } });

      expect(summary(entries)).toEqual(['address:removed', 'address.city:added']);
    });

    it('keeps the order of the side that has the property first, and puts what only the other has after', () => {
      const { entries } = diffValues({ b: 1, a: 1 }, { c: 2, a: 2, b: 2 });

      expect(entries.map((entry) => entry.path)).toEqual(['b', 'a', 'c']);
    });
  });

  describe('what is the same', () => {
    it('is left out unless it is asked for, and counted either way', () => {
      const hidden = diffValues({ a: 1, b: 2, c: 3 }, { a: 1, b: 9, c: 3 });
      expect(summary(hidden.entries)).toEqual(['b:changed']);
      expect(hidden.unchangedCount).toBe(2);

      const shown = diffValues({ a: 1, b: 2, c: 3 }, { a: 1, b: 9, c: 3 }, { hideUnchanged: false });
      expect(summary(shown.entries)).toEqual(['a:unchanged', 'b:changed', 'c:unchanged']);
      expect(shown.unchangedCount).toBe(2);
    });

    it('is everything that is equal: null with null, the empty list with the empty list, false with false and an empty text with an empty text', () => {
      const { entries, unchangedCount } = diffValues({ a: null, b: [], c: false, d: '', e: {} }, { a: null, b: [], c: false, d: '', e: {} });

      expect(entries).toEqual([]);
      expect(unchangedCount).toBe(5);
    });
  });

  describe('type changes', () => {
    it('is a change when a number is now the text of the number, and says the type changed', () => {
      const { entries } = diffValues({ amount: 5 }, { amount: '5' });

      expect(entries).toHaveLength(1);
      expect(entries[0]).toMatchObject({ kind: 'changed', typeChanged: true, before: { type: 'number' }, after: { type: 'text' } });
    });

    it('is a change when a text is now a yes or no', () => {
      expect(diffValues({ active: 'true' }, { active: true }).entries[0]).toMatchObject({ kind: 'changed', typeChanged: true });
    });

    it('is not a type change to nothing, or from it, or between two values of one type', () => {
      const { entries } = diffValues({ a: 'x', b: null, c: 1 }, { a: null, b: 'y', c: 2 });

      expect(entries.map((entry) => entry.typeChanged)).toEqual([false, false, false]);
    });

    it('is not a change when the same value has the same type, however it is written', () => {
      expect(diffValues({ n: 1.0, s: 'x' }, { n: 1, s: 'x' }).entries).toEqual([]);
    });

    it('does not take 0 for false, nor an empty text for nothing: they are different values', () => {
      expect(summary(diffValues({ a: 0, b: '', c: null }, { a: false, b: null, c: '' }).entries)).toEqual(['a:changed', 'b:changed', 'c:changed']);
    });
  });

  describe('null and undefined', () => {
    it('is a change from a value to nothing, and from nothing to a value, and nothing is not a missing property', () => {
      const { entries } = diffValues({ email: 'ada@example.test', phone: null }, { email: null, phone: '+971' });

      expect(entries[0]).toMatchObject({ path: 'email', kind: 'changed', after: { type: 'null' } });
      expect(entries[1]).toMatchObject({ path: 'phone', kind: 'changed', before: { type: 'null' } });
    });

    it('is a property that is undefined being absent: nothing to compare on that side', () => {
      expect(summary(diffValues({ a: 1, b: undefined }, { a: 1, b: 2 }).entries)).toEqual(['b:added']);
    });
  });

  describe('large values', () => {
    it('keeps a long text whole: it is the screen that cuts it short, with a way to see the rest', () => {
      const long = 'x'.repeat(50_000);

      expect(diffValues({ note: 'short' }, { note: long }).entries[0].after).toEqual({ type: 'text', value: long });
    });

    it('returns no more entries than it is allowed to, and says how many were left out', () => {
      const wide = Object.fromEntries(Array.from({ length: 12 }, (_, index) => [`p${index}`, index]));

      const result = diffValues(null, wide, { maxEntries: 5 });

      expect(result.entries).toHaveLength(5);
      expect(result.omitted).toBe(7);
    });

    it('allows a few hundred by default, which is more than a record has', () => {
      const wide = Object.fromEntries(Array.from({ length: DEFAULT_MAX_ENTRIES + 20 }, (_, index) => [`p${index}`, index]));

      const result = diffValues(null, wide);

      expect(result.entries).toHaveLength(DEFAULT_MAX_ENTRIES);
      expect(result.omitted).toBe(20);
    });

    it('does not fall over for a limit that is not one', () => {
      expect(diffValues(null, { a: 1 }, { maxEntries: -3 })).toMatchObject({ entries: [], omitted: 1 });
    });
  });
});
