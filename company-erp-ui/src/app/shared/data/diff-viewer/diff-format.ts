import { formatDate, isDateOnly } from '../../forms/date-picker/dates';
import type { UiText } from '../../ui-text';
import { fillText } from '../format';
import { formatInstant, formatInstantUtc, isInstantText, toInstant } from '../instants';
import type { DiffEntry, Leaf, Segment } from './diff';

// What the diff viewer says about a property and its values, as plain functions: the names a person reads instead of the names a programmer
// wrote, the words for a value, and how much of a long one is shown.

/** Names for what the diff shows. Both parts are optional, and what is not named is shown as it is written, made readable. */
export interface DiffLabels {
  /** The display names of properties, by dotted path: `{ displayName: 'Full name', 'address.city': 'Town' }`. */
  readonly properties?: Readonly<Record<string, string>>;
  /** The words for the values of a property, by dotted path and then by value: `{ roleId: { '3': 'Viewer', '5': 'Accountant' } }`. */
  readonly values?: Readonly<Record<string, Readonly<Record<string, string>>>>;
}

/** The words of the library that the functions below need: a subset of `UiText`, so that a test or a screen can give just these. */
export type DiffWords = Pick<
  UiText,
  | 'diffEmpty'
  | 'diffEmptyText'
  | 'diffEmptyList'
  | 'diffEmptyObject'
  | 'diffYes'
  | 'diffNo'
  | 'diffItem'
  | 'diffTypeText'
  | 'diffTypeNumber'
  | 'diffTypeYesNo'
  | 'diffTypeList'
  | 'diffTypeObject'
>;

/** A name made of words: `displayName`, `display_name` and `DisplayName` are "Display name"; letters that are all capitals stay so ("VAT number"). */
export function humanize(name: string): string {
  const words = name
    .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
    .replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2')
    .replace(/[_\-\s]+/g, ' ')
    .trim()
    .split(' ')
    .filter((word) => word !== '')
    .map((word) => (word.length > 1 && word === word.toUpperCase() && /[A-Z]/.test(word) ? word : word.toLowerCase()));

  const text = words.join(' ');
  return text === '' ? name : text.charAt(0).toUpperCase() + text.slice(1);
}

/** The path of a property without the positions in its arrays: `roleIds.0` and `roleIds.1` are both `roleIds`, which is what a screen knows names for. */
const withoutPositions = (segments: readonly Segment[]): string => segments.filter((segment) => typeof segment === 'string').join('.');

/** The words for a value of a property, if the screen gave any: by the exact path first, then by the path without array positions. */
export function valueLabel(entry: Pick<DiffEntry, 'path' | 'segments'>, leaf: Leaf | null, labels: DiffLabels | null | undefined): string | undefined {
  if (leaf === null || leaf.value === null || labels?.values === undefined) {
    return undefined;
  }

  const key = String(leaf.value);
  return labels.values[entry.path]?.[key] ?? labels.values[withoutPositions(entry.segments)]?.[key];
}

/**
 * What a property is called. The screen's name for its path if it has one; otherwise each step of the path made readable and the steps joined by
 * " › " (`address.city` is "Address › City"), and a position in an array is "Item 3" (they are counted from 1 for a person).
 *
 * `idShown` says the values of the property are shown as words (`roleId` 5 as "Accountant"): then the name loses its "id" ("Role").
 */
export function propertyName(entry: Pick<DiffEntry, 'path' | 'segments'>, labels: DiffLabels | null | undefined, words: Pick<UiText, 'diffItem'>, idShown = false): string {
  const given = labels?.properties?.[entry.path];
  if (given !== undefined) {
    return given;
  }

  return entry.segments
    .map((segment, index) => {
      if (typeof segment === 'number') {
        return fillText(words.diffItem, { n: segment + 1 });
      }

      const prefix = entry.segments.slice(0, index + 1).join('.');
      const named = labels?.properties?.[prefix];
      if (named !== undefined) {
        return named;
      }

      const text = humanize(segment);
      // "Role id" becomes "Role" once its value is "Accountant" and not 5; a property that is only "id" keeps its name.
      return idShown && index === entry.segments.length - 1 && / id$/i.test(text) ? text.slice(0, -3) : text;
    })
    .join(' › ');
}

export type ShownKind = 'empty' | 'text' | 'number' | 'boolean' | 'date' | 'instant';

/** A value, as it is to be read. */
export interface ShownValue {
  readonly text: string;
  /** `empty` is a word about there being nothing (it is drawn quieter); `instant` and `date` are a time and a day that were written as one. */
  readonly kind: ShownKind;
  /** For a moment: its ISO text, for a `<time>`, and the same moment in UTC, for a person in another zone. */
  readonly instant?: { readonly iso: string; readonly utc: string };
  /** For a value that was given words (`Accountant`): what it was before. */
  readonly raw?: string;
}

/** A leaf as it is read: nothing is "empty", yes and no are words, a day and a moment are in the person's own way of writing them, and the rest is as it is. */
export function describeLeaf(leaf: Leaf, words: DiffWords, label?: string): ShownValue {
  if (label !== undefined) {
    return { text: label, kind: 'text', raw: String(leaf.value) };
  }

  switch (leaf.type) {
    case 'null':
      return { text: words.diffEmpty, kind: 'empty' };
    case 'list':
      return { text: words.diffEmptyList, kind: 'empty' };
    case 'object':
      return { text: words.diffEmptyObject, kind: 'empty' };
    case 'boolean':
      return { text: leaf.value === true ? words.diffYes : words.diffNo, kind: 'boolean' };
    case 'number':
      return { text: String(leaf.value), kind: 'number' };
    case 'text': {
      const text = String(leaf.value);
      if (text === '') {
        return { text: words.diffEmptyText, kind: 'empty' };
      }
      if (isInstantText(text)) {
        const moment = toInstant(text);
        if (moment !== null) {
          return { text: formatInstant(moment, { seconds: true }), kind: 'instant', instant: { iso: moment.toISOString(), utc: formatInstantUtc(moment) } };
        }
      }
      return isDateOnly(text) ? { text: formatDate(text), kind: 'date' } : { text, kind: 'text' };
    }
  }
}

/** What kind of value a leaf is, in a word, for a property that changed from one kind to another. */
export function typeName(leaf: Leaf, words: DiffWords): string {
  switch (leaf.type) {
    case 'number':
      return words.diffTypeNumber;
    case 'boolean':
      return words.diffTypeYesNo;
    case 'list':
      return words.diffTypeList;
    case 'object':
      return words.diffTypeObject;
    default:
      return words.diffTypeText;
  }
}

export interface TruncateLimits {
  /** The most characters shown. */
  readonly maxLength: number;
  /** The most lines shown. */
  readonly maxLines: number;
}

export interface Truncated {
  readonly text: string;
  /** There is more than `text` says. */
  readonly cut: boolean;
}

/** The start of a long text: its first lines, as many as are allowed, and no more characters than are allowed, ending in an ellipsis when something is left out. */
export function truncateText(text: string, { maxLength, maxLines }: TruncateLimits): Truncated {
  const lines = text.split('\n');
  const byLines = lines.length > maxLines ? lines.slice(0, maxLines).join('\n') : text;
  const byLength = byLines.length > maxLength ? byLines.slice(0, maxLength) : byLines;
  if (byLength.length === text.length) {
    return { text, cut: false };
  }

  // Not in the middle of a word, if the cut can be made a little earlier.
  const edge = byLength.length < byLines.length ? byLength.lastIndexOf(' ') : -1;
  const kept = edge > byLength.length * 0.6 ? byLength.slice(0, edge) : byLength;
  return { text: `${kept.trimEnd()}…`, cut: true };
}
