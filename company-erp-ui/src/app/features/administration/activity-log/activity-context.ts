import type { DiffLabels } from '@erp/ui';
import type { ActivityDetail } from './activity-models';

// What an entry's metadata says that a screen can use: the whole working context a change moved from and to, the record's own name, the reason, and the
// words for the ids in its values. The metadata is whatever the entry's writer knew, so every reader here takes what it finds and nothing else, and has an
// answer for an entry that says none of it (an older entry, or a writer that did not know). The shapes are those the Audit service documents:
//
//   label, labels: { record, company?, branch?, financialPeriod?, values?: { property: { id: name } } }
//   reason                                       for what takes one (reopening a closed year or period)
//   old, new: { companyId, company, branchId, branch, financialYearId, financialYear, financialPeriodId, financialPeriod }   for a change of the context

type Json = Readonly<Record<string, unknown>>;

const isObject = (value: unknown): value is Json => typeof value === 'object' && value !== null && !Array.isArray(value);

/** What a writer put for the name of something: the text, unless it is blank. */
const nameOf = (value: unknown): string | null => (typeof value === 'string' && value.trim() !== '' ? value : null);

/** An id that a writer gave (a number, or the text of one), as text. */
const idOf = (value: unknown): string | null => (typeof value === 'number' || (typeof value === 'string' && value.trim() !== '') ? String(value) : null);

// --- the working context ----------------------------------------------------------------------------------------------------

const CONTEXT_CHANGES: ReadonlySet<string> = new Set(['ChangeActiveCompany', 'ChangeActiveBranch', 'ChangeActiveFinancialPeriod']);

/**
 * The kinds of entry that are a person choosing where to work: one for a change of company, of branch and of financial period (named after the outermost
 * thing that changed), each carrying the whole old and the whole new context.
 */
export const isContextChange = (activityType: string): boolean => CONTEXT_CHANGES.has(activityType);

/** Where a person works, by name: the company, the branch, the financial year and the financial period. Something that was not chosen has no name. */
export interface ContextSide {
  readonly company: string | null;
  readonly branch: string | null;
  readonly financialYear: string | null;
  readonly financialPeriod: string | null;
}

/** A change of the working context: where the person was (nothing, for the first time they chose) and where they are. */
export interface ContextChange {
  readonly from: ContextSide | null;
  readonly to: ContextSide;
}

type Entry = Pick<ActivityDetail, 'activityType' | 'oldValues' | 'newValues' | 'additionalMetadata'>;

/**
 * One side of the context, from the names the metadata gives. A part that has an id and no name is `#7`, which is at least something to go by; one that
 * the writer says there is none of (`branch: null`, and no `branchId`) is believed and has none; and one that the writer says nothing at all of is looked
 * for in the entry's values, which hold the ids.
 */
function sideOf(written: unknown, ids: Json | null): ContextSide | null {
  const named = isObject(written) ? written : null;
  const part = (name: string, idName: string): string | null => {
    const text = nameOf(named?.[name]);
    if (text !== null) {
      return text;
    }

    const said = named !== null && (Object.hasOwn(named, name) || Object.hasOwn(named, idName));
    const id = idOf(named?.[idName]) ?? (said ? null : idOf(ids?.[idName]));
    return id === null ? null : `#${id}`;
  };

  const side: ContextSide = {
    company: part('company', 'companyId'),
    branch: part('branch', 'branchId'),
    financialYear: part('financialYear', 'financialYearId'),
    financialPeriod: part('financialPeriod', 'financialPeriodId'),
  };
  return Object.values(side).some((value) => value !== null) ? side : null;
}

/** Where a context change moved the person from and to, or nothing when the entry is not one or says nothing of it. */
export function contextChangeOf(entry: Entry): ContextChange | null {
  if (!isContextChange(entry.activityType)) {
    return null;
  }

  const meta = entry.additionalMetadata;
  const to = sideOf(meta?.['new'], entry.newValues);
  return to === null ? null : { from: sideOf(meta?.['old'], entry.oldValues), to };
}

const CONTEXT_ROWS: readonly (readonly [keyof ContextSide, string])[] = [
  ['company', 'Company'],
  ['branch', 'Branch'],
  ['financialYear', 'Financial year'],
  ['financialPeriod', 'Financial period'],
];

/**
 * A change of context as two objects the diff viewer can compare, with the words a person reads for each part. A part that neither side has (a person
 * who works in a company with no branches) is left out, so that "from … to …" says only what there is.
 */
export function contextComparison(change: ContextChange): { readonly from: Record<string, string | null> | null; readonly to: Record<string, string | null> } {
  const rows = CONTEXT_ROWS.filter(([key]) => change.to[key] !== null || change.from?.[key] != null);
  const build = (side: ContextSide | null): Record<string, string | null> => Object.fromEntries(rows.map(([key, name]) => [name, side?.[key] ?? null]));
  return { from: change.from === null ? null : build(change.from), to: build(change.to) };
}

// --- names ------------------------------------------------------------------------------------------------------------------

/** The name of the record the entry is about, as its writer knew it: `labels.record`, which every entry has, or the `label` it was written with before that. */
export function recordNameOf(entry: Pick<ActivityDetail, 'additionalMetadata'>): string | null {
  const meta = entry.additionalMetadata;
  const labels = isObject(meta?.['labels']) ? meta['labels'] : null;
  return nameOf(labels?.['record']) ?? nameOf(meta?.['label']);
}

/** The reason an entry says it was done for (reopening a year takes one), if it says. */
export function reasonOf(entry: Pick<ActivityDetail, 'additionalMetadata'>): string | null {
  return nameOf(entry.additionalMetadata?.['reason']);
}

/**
 * The words for the ids in an entry's values, from what its writer put in `labels.values` (`{ roleId: { '3': 'Accountant' } }`: the property, the id, and
 * what it stood for), so that a change reads "Viewer → Accountant" and not "3 → 5". What is not there is not made up: a value without words is shown as
 * it is.
 */
export function diffLabelsOf(entry: Pick<ActivityDetail, 'additionalMetadata'>): DiffLabels | undefined {
  const labels = entry.additionalMetadata?.['labels'];
  const byProperty = isObject(labels) && isObject(labels['values']) ? labels['values'] : null;
  if (byProperty === null) {
    return undefined;
  }

  const values: Record<string, Record<string, string>> = {};
  for (const [property, byId] of Object.entries(byProperty)) {
    if (!isObject(byId)) {
      continue;
    }

    for (const [id, words] of Object.entries(byId)) {
      const text = nameOf(words);
      if (text !== null) {
        (values[property] ??= {})[id] = text;
      }
    }
  }
  return Object.keys(values).length > 0 ? { values } : undefined;
}

/** The names of the properties an entry changed, made readable, for the sentence under it in a history. */
export function changedPropertiesText(names: readonly string[] | null | undefined, humanize: (name: string) => string): string {
  const shown = (names ?? []).filter((name) => name !== '').map(humanize);
  return shown.length === 0 ? '' : `Changed: ${shown.join(', ')}.`;
}
