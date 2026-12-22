import { formatDate } from '@erp/ui';
import type { QuotationLine, RevisionLineInput } from './quotation-models';

/** What a revision asks for one item, as a person decides it. */
export interface AskedItem {
  readonly itemId: number | null;
  readonly itemCode: string | null;
  readonly description: string;
  readonly specification: string | null;
  readonly manufacturerName: string | null;
  readonly partNumber: string | null;
  readonly quantity: number;
  readonly unitId: number | null;
  readonly unitCode: string | null;
  readonly requiredDate: string | null;
}

/** One row of a new revision: an item of the version before, or one that is added. An item that is left out stays in the table, so that it can be put back. */
export interface RevisionRow {
  /** Tells the rows apart: the number of an item that was there, a number below zero for one that is added. */
  readonly key: number;
  /** The item as the version before asked for it; null for one that is added. */
  readonly before: QuotationLine | null;
  readonly now: AskedItem;
  readonly leftOut: boolean;
}

export const askedOf = (line: QuotationLine): AskedItem => ({
  itemId: line.itemId,
  itemCode: line.itemCode,
  description: line.description,
  specification: line.specification,
  manufacturerName: line.manufacturerName,
  partNumber: line.partNumber,
  quantity: line.quantity,
  unitId: line.unitId,
  unitCode: line.unitCode,
  requiredDate: line.requiredDate,
});

/** The rows a new revision starts with: everything the latest version asks for, as it asks for it. */
export const rowsOf = (lines: readonly QuotationLine[]): readonly RevisionRow[] => lines.map((line) => ({ key: line.number, before: line, now: askedOf(line), leftOut: false }));

/** A new row for an item that is added: its key is below every other's. */
export const addedRow = (rows: readonly RevisionRow[], now: AskedItem): RevisionRow => ({ key: Math.min(0, ...rows.map((row) => row.key)) - 1, before: null, now, leftOut: false });

const same = (one: string | null, other: string | null): boolean => (one ?? '') === (other ?? '');

/** What is said of an item the version before did not ask for, here and by the server. */
export const NEW_ITEM = 'New item';

/**
 * What a row asks differently from the version before, in the words the supplier's sheet will have for it (the server works them out again, from what is saved). Nothing for one that is asked
 * as before.
 */
export function differencesOf(row: RevisionRow): readonly string[] {
  const { before, now } = row;
  if (row.leftOut) {
    return ['Left out'];
  }
  if (before === null) {
    return [NEW_ITEM];
  }

  const none = 'not said';
  return [
    ...(before.quantity === now.quantity ? [] : [`Quantity was ${before.quantity}`]),
    ...(same(before.unitCode, now.unitCode) ? [] : [`Unit was ${before.unitCode ?? none}`]),
    ...(before.requiredDate === now.requiredDate ? [] : [`Needed by was ${before.requiredDate === null ? none : formatDate(before.requiredDate)}`]),
    ...(same(before.description, now.description) ? [] : ['Description changed']),
    ...(same(before.specification, now.specification) ? [] : ['Specification changed']),
    ...(same(before.manufacturerName, now.manufacturerName) ? [] : [`Manufacturer was ${before.manufacturerName ?? none}`]),
    ...(same(before.partNumber, now.partNumber) ? [] : [`Part number was ${before.partNumber ?? none}`]),
  ];
}

export const asksForSomething = (rows: readonly RevisionRow[]): boolean => rows.some((row) => !row.leftOut);

/** What is sent: the items that are asked for, each with its number when the version before had it. */
export const revisionLinesOf = (rows: readonly RevisionRow[]): readonly RevisionLineInput[] =>
  rows
    .filter((row) => !row.leftOut)
    .map(({ before, now }) => ({
      number: before?.number ?? null,
      itemId: before === null ? now.itemId : null,
      description: now.description,
      specification: now.specification,
      manufacturerName: now.manufacturerName,
      partNumber: now.partNumber,
      quantity: now.quantity,
      unitId: now.unitId,
      requiredDate: now.requiredDate,
    }));
