// The pure part of the diff viewer: what changed between two JSON values, with no component and no words in it.
//
// Both values are flattened to the paths of their leaves (`address.city`, `lines.0.quantity`), because that is what a person compares: a property
// and what it was, and what it is. The properties of the two sides are matched by path, so a nested object that gained one property is one
// added line and not the whole object changed. An array is flattened by position like an object is by name.

export type DiffKind = 'added' | 'removed' | 'changed' | 'unchanged';

/**
 * What a leaf is. `list` and `object` are the EMPTY list and the EMPTY object, which have nothing under them to be a leaf of their own; a full
 * one is flattened into the leaves below it. `null` is nothing (and a property that is `undefined` is not there at all).
 */
export type LeafType = 'null' | 'text' | 'number' | 'boolean' | 'list' | 'object';

export interface Leaf {
  readonly type: LeafType;
  readonly value: string | number | boolean | null;
}

/** A place in a value: a name in an object, or a position (from 0) in an array. */
export type Segment = string | number;

export interface DiffEntry {
  /** The dotted path of the property: `address.city`, `lines.0.quantity`. It is what the two sides are matched by. */
  readonly path: string;
  readonly segments: readonly Segment[];
  readonly kind: DiffKind;
  /** What it was; `null` when the property was not there (it was added). */
  readonly before: Leaf | null;
  /** What it is; `null` when the property is not there any more (it was removed). */
  readonly after: Leaf | null;
  /** It was one kind of value and is another (the number 5 and the text "5"), which the two would not show by themselves. A change to or from nothing is not one. */
  readonly typeChanged: boolean;
}

export interface DiffOptions {
  /** Leave out the properties that are the same on both sides. Default: yes. They are still counted. */
  readonly hideUnchanged?: boolean;
  /** How many levels of objects and arrays are flattened; what is deeper is one leaf of text (its JSON). Default: 8. */
  readonly maxDepth?: number;
  /** The most entries that are returned; the rest are counted. Default: 400. */
  readonly maxEntries?: number;
}

export interface DiffResult {
  readonly entries: readonly DiffEntry[];
  /** How many properties are the same on both sides, whether they are in `entries` or not. */
  readonly unchangedCount: number;
  /** How many entries were left out because there were more than `maxEntries`. */
  readonly omitted: number;
}

export const DEFAULT_MAX_DEPTH = 8;
export const DEFAULT_MAX_ENTRIES = 400;

/** A leaf and where it is. */
export interface FlatLeaf {
  readonly segments: readonly Segment[];
  readonly leaf: Leaf;
}

const isPlainObject = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value);

const NOTHING: Leaf = { type: 'null', value: null };

function leafOf(value: unknown): Leaf {
  switch (typeof value) {
    case 'string':
      return { type: 'text', value };
    case 'number':
      return Number.isFinite(value) ? { type: 'number', value } : { type: 'text', value: String(value) };
    case 'boolean':
      return { type: 'boolean', value };
    default:
      // `null`, and what JSON cannot say (a bigint, a function): the first is nothing, the others are shown as the text they would be.
      return value === null || value === undefined ? NOTHING : { type: 'text', value: String(value) };
  }
}

/** The path of a place: its segments joined by dots. The value of something that is not an object or a list has no segments, and is `value`. */
export const pathOf = (segments: readonly Segment[]): string => (segments.length === 0 ? 'value' : segments.join('.'));

/** Every leaf of a value, by path, in the order the value has them. */
export function flatten(value: unknown, maxDepth = DEFAULT_MAX_DEPTH): ReadonlyMap<string, FlatLeaf> {
  const leaves = new Map<string, FlatLeaf>();
  const put = (segments: readonly Segment[], leaf: Leaf): void => void leaves.set(pathOf(segments), { segments, leaf });

  const walk = (current: unknown, segments: readonly Segment[], depth: number): void => {
    if (Array.isArray(current)) {
      if (current.length === 0) {
        // An empty list is a value of the property it is in; as the whole of what was recorded it is nothing recorded.
        if (segments.length > 0) {
          put(segments, { type: 'list', value: null });
        }
      } else if (depth >= maxDepth) {
        put(segments, { type: 'text', value: JSON.stringify(current) });
      } else {
        current.forEach((item, index) => walk(item, [...segments, index], depth + 1));
      }
      return;
    }

    if (isPlainObject(current)) {
      const names = Object.keys(current).filter((name) => current[name] !== undefined);
      if (names.length === 0) {
        if (segments.length > 0) {
          put(segments, { type: 'object', value: null });
        }
      } else if (depth >= maxDepth) {
        put(segments, { type: 'text', value: JSON.stringify(current) });
      } else {
        names.forEach((name) => walk(current[name], [...segments, name], depth + 1));
      }
      return;
    }

    put(segments, leafOf(current));
  };

  // Nothing at all (no values were recorded, or an empty object) has no leaves; a value that is not an object is one leaf of its own.
  if (value !== null && value !== undefined) {
    walk(value, [], 0);
  }
  return leaves;
}

const same = (a: Leaf, b: Leaf): boolean => a.type === b.type && Object.is(a.value, b.value);

/** What changed from `before` to `after`: each property of either, in the order of the first that has it, and what became of it. */
export function diffValues(before: unknown, after: unknown, options: DiffOptions = {}): DiffResult {
  const { hideUnchanged = true, maxDepth = DEFAULT_MAX_DEPTH, maxEntries = DEFAULT_MAX_ENTRIES } = options;
  const was = flatten(before, maxDepth);
  const is = flatten(after, maxDepth);

  const entries: DiffEntry[] = [];
  let unchangedCount = 0;

  for (const path of new Set([...was.keys(), ...is.keys()])) {
    const old = was.get(path);
    const now = is.get(path);
    const segments = (old ?? now)?.segments ?? [];

    let kind: DiffKind;
    if (old === undefined) {
      kind = 'added';
    } else if (now === undefined) {
      kind = 'removed';
    } else if (same(old.leaf, now.leaf)) {
      kind = 'unchanged';
      unchangedCount++;
    } else {
      kind = 'changed';
    }

    if (kind === 'unchanged' && hideUnchanged) {
      continue;
    }

    entries.push({
      path,
      segments,
      kind,
      before: old?.leaf ?? null,
      after: now?.leaf ?? null,
      typeChanged: old !== undefined && now !== undefined && old.leaf.type !== now.leaf.type && old.leaf.type !== 'null' && now.leaf.type !== 'null',
    });
  }

  return { entries: entries.slice(0, Math.max(0, maxEntries)), unchangedCount, omitted: Math.max(0, entries.length - Math.max(0, maxEntries)) };
}
