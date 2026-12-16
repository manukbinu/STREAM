import { FormArray, FormControl, FormGroup, Validators, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { textOrNull } from '@erp/core/records';
import type { FormSaveResult } from '@erp/ui';
import { MANUFACTURER_NUMBERS, type ItemManufacturer, type ItemManufacturerInput, type ManufacturerNumberKey, type ManufacturerNumberValues } from './item-models';

/** The controls of one line of an item's manufacturers: which manufacturer, and each of the numbers that manufacturer gives the item (`MANUFACTURER_NUMBERS`). */
export type ManufacturerLineControls = { readonly manufacturerId: FormControl<number | null> } & Readonly<Record<ManufacturerNumberKey, FormControl<string>>>;

export type ManufacturerLine = FormGroup<ManufacturerLineControls>;

/** The lines of the Manufacturer part numbers tab: one for each manufacturer of the item, in the order they are drawn. */
export type ManufacturerLines = FormArray<ManufacturerLine>;

/** What one line holds: the manufacturer (none yet, for a line that was just added), and each number as text (what was not typed is the empty text). */
export interface ManufacturerLineValue extends ManufacturerNumberValues<string> {
  readonly manufacturerId: number | null;
}

/** The error of a line that has a number and no manufacturer to say whose it is. */
export const MANUFACTURER_NEEDED = 'manufacturerNeeded';
/** The error of a line whose manufacturer is on an earlier line already: `{ line }` says which, counting from 1. */
export const MANUFACTURER_REPEATED = 'manufacturerRepeated';

/** What a line holds for this manufacturer and these numbers, where each that is not given is empty. */
export function lineValue(manufacturerId: number | null, numbers: Partial<ManufacturerNumberValues> = {}): ManufacturerLineValue {
  return { manufacturerId, ...(Object.fromEntries(MANUFACTURER_NUMBERS.map(({ key }) => [key, numbers[key] ?? ''])) as ManufacturerNumberValues<string>) };
}

/** Whether any of the numbers of a line has something in it (the spaces round it are nothing). */
const hasNumber = (numbers: Partial<ManufacturerNumberValues<string | null | undefined>>): boolean => MANUFACTURER_NUMBERS.some(({ key }) => (numbers[key] ?? '').trim() !== '');

/** A line with nothing in it, no manufacturer and none of the numbers: the person added it and did not use it, so it is not sent. */
export const isEmptyLine = (line: ManufacturerLineValue): boolean => line.manufacturerId === null && !hasNumber(line);

/** The position of the first line that holds this manufacturer, or -1. */
function firstLineOf(lines: ManufacturerLines, manufacturerId: number): number {
  return lines.controls.findIndex((line) => line.controls.manufacturerId.value === manufacturerId);
}

/**
 * What is wrong with the manufacturer of a line, which can only be told with the rest of the line and the lines before it (so it is read when the control is checked, from
 * the control's parents): a number with no manufacturer, or a manufacturer that an earlier line has already. A manufacturer is on an item once, so the second line is
 * the one that is marked.
 */
export const manufacturerOfLine: ValidatorFn = (control): ValidationErrors | null => {
  const line = control.parent;
  const manufacturerId: unknown = control.value;
  if (manufacturerId === null || manufacturerId === undefined) {
    const typed = MANUFACTURER_NUMBERS.some(({ key }) => {
      const text: unknown = line?.get(key)?.value;
      return typeof text === 'string' && text.trim() !== '';
    });
    return typed ? { [MANUFACTURER_NEEDED]: true } : null;
  }

  const lines = line?.parent;
  if (!(lines instanceof FormArray) || typeof manufacturerId !== 'number') {
    return null;
  }

  const first = firstLineOf(lines as ManufacturerLines, manufacturerId);
  return first >= 0 && lines.controls[first] !== line ? { [MANUFACTURER_REPEATED]: { line: first + 1 } } : null;
};

/**
 * A line of the table, with what it starts with (nothing, for a line the person has just added). Its checks are its own: the manufacturer is checked with the rest of the line
 * (`manufacturerOfLine`), each number may be as long as `MANUFACTURER_NUMBERS` says, and typing a number into a line that has no manufacturer is told at once, not when the person
 * gets to Save.
 */
export function manufacturerLine(value: ManufacturerLineValue = lineValue(null)): ManufacturerLine {
  const numbers = Object.fromEntries(
    MANUFACTURER_NUMBERS.map(({ key, max }) => [key, new FormControl(value[key], { nonNullable: true, validators: [Validators.maxLength(max)] })]),
  ) as Record<ManufacturerNumberKey, FormControl<string>>;
  const line: ManufacturerLine = new FormGroup({
    manufacturerId: new FormControl<number | null>(value.manufacturerId, { validators: [manufacturerOfLine] }),
    ...numbers,
  });

  // The manufacturer was checked before it had a line to be checked with.
  line.controls.manufacturerId.updateValueAndValidity({ emitEvent: false });
  line.valueChanges.subscribe(() => {
    const maker = line.controls.manufacturerId;
    const needed = maker.value === null && hasNumber(line.getRawValue());
    // The manufacturer is checked again only when what is said of it would change: a number typed letter by letter into a line that has a manufacturer asks nothing of it.
    if (needed !== (maker.errors?.[MANUFACTURER_NEEDED] !== undefined)) {
      maker.updateValueAndValidity();
    }
  });
  return line;
}

/**
 * The lines of the table, holding these values in this order. The lines keep the marks of repeated manufacturers right for as long as they live: a line added, taken away, or given
 * another manufacturer changes what the lines after it say, and each of those checks only itself when its own value changes.
 */
export function manufacturerLinesFrom(values: readonly ManufacturerLineValue[]): ManufacturerLines {
  const lines: ManufacturerLines = new FormArray<ManufacturerLine>(values.map((value) => manufacturerLine(value)));
  // A line was checked before it had lines to be checked against.
  markRepeats(lines);

  let marking = false;
  lines.valueChanges.subscribe(() => {
    // Checking a line says that it changed: that is not another change to look at.
    if (!marking) {
      marking = true;
      try {
        markRepeats(lines);
      } finally {
        marking = false;
      }
    }
  });
  return lines;
}

/** The lines of an item as the server named them, in its order: a line for each manufacturer, with the numbers the item has for it. */
export function linesOfManufacturers(manufacturers: readonly ItemManufacturer[]): ManufacturerLines {
  return manufacturerLinesFrom(manufacturers.map((maker) => lineValue(maker.id, maker)));
}

/**
 * Makes what each line says of its manufacturer being repeated agree with the lines as they are now. A line is checked when its own value changes; this is for the lines that
 * did not change and are not what they were: the manufacturer that was the first on an earlier line has been changed, or taken away, or another line was put before it.
 */
export function markRepeats(lines: ManufacturerLines): void {
  const firstSeen = new Map<number, number>();
  lines.controls.forEach((line, position) => {
    const maker = line.controls.manufacturerId;
    const id = maker.value;
    let earlier: number | undefined;
    if (id !== null) {
      earlier = firstSeen.get(id);
      if (earlier === undefined) {
        firstSeen.set(id, position);
      }
    }

    const said = (maker.errors?.[MANUFACTURER_REPEATED] as { readonly line: number } | undefined)?.line;
    if (said !== (earlier === undefined ? undefined : earlier + 1)) {
      maker.updateValueAndValidity();
    }
  });
}

/** The lines that are sent, and where each was in the table: the server counts the lines it was sent, and a line it complains of is a row of the table that may be some places further down. */
export interface SentLines {
  readonly inputs: readonly ItemManufacturerInput[];
  /** For each line sent, its place in the table (from 0). */
  readonly positions: readonly number[];
}

/**
 * What the form sends for the lines it holds: all of them, in the order they are drawn, with each number as the server takes it (the words without the spaces round them, or none).
 * A line with nothing in it, no manufacturer and none of the numbers, is a line the person added and did not use: it is left out, not sent.
 */
export function sentLines(values: readonly ManufacturerLineValue[]): SentLines {
  const inputs: ItemManufacturerInput[] = [];
  const positions: number[] = [];
  values.forEach((line, position) => {
    if (!isEmptyLine(line)) {
      const numbers = Object.fromEntries(MANUFACTURER_NUMBERS.map(({ key }) => [key, textOrNull(line[key])])) as ManufacturerNumberValues;
      inputs.push({ manufacturerId: line.manufacturerId, ...numbers });
      positions.push(position);
    }
  });
  return { inputs, positions };
}

/** A field of one line, as the server may spell it: `manufacturers[2].partNumber`, `Manufacturers.2.ModelNumber`, `$.manufacturers[2].manufacturerId`. */
const OF_A_LINE = /^(\$\.?)?manufacturers(?:\[(\d+)\]|\.(\d+))(.*)$/i;
/** The lines as a whole (a manufacturer named twice, one that cannot be chosen), as the server may spell it: `manufacturers`, `Manufacturers`, `$.manufacturers`. */
const OF_THE_LINES = /^(\$\.?)?manufacturers$/i;

/**
 * The server numbers the lines it was sent, and the table has lines it did not send (the empty ones), so `manufacturers[1].modelNumber` may be the third row. The fields of a
 * line are renamed to the row they belong to, so that `applyServerErrors` puts them beside the right cell; a line the server names without a field is about its manufacturer.
 * What is said of the lines as a whole has no cell: it goes under one name, `manufacturers`, for the form to say above itself as it says what it has to of the customers' numbers.
 */
export function placeManufacturerErrors<T>(result: FormSaveResult<T>, positions: readonly number[]): FormSaveResult<T> {
  if (result.ok || result.fieldErrors === undefined) {
    return result;
  }

  const fieldErrors: Record<string, readonly string[]> = {};
  for (const [key, messages] of Object.entries(result.fieldErrors)) {
    const found = OF_A_LINE.exec(key);
    const position = found === null ? undefined : positions[Number(found[2] ?? found[3])];
    // A line that was not sent, or one the server numbers beyond what it was sent, has no row to go to: it is left as the server named it.
    const renamed = OF_THE_LINES.test(key)
      ? 'manufacturers'
      : found === null || position === undefined
        ? key
        : `${found[1] ?? ''}manufacturers[${position}]${found[4] === '' ? '.manufacturerId' : found[4]}`;
    fieldErrors[renamed] = [...(fieldErrors[renamed] ?? []), ...messages];
  }

  return { ...result, fieldErrors };
}
