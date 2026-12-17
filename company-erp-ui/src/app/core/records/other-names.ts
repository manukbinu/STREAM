import type { ValidatorFn } from '@angular/forms';
import { provideValidationMessages } from '@erp/ui';

/**
 * The most other names a unit of measure or a manufacturer (a supplier of the Manufacturer category) can have, and the longest of them: the limits the server holds them to.
 * It is in the core because two features use it (Procurement's units of measure and Operations' suppliers), and a feature never reaches into another.
 */
export const MAX_OTHER_NAMES = 20;
export const MAX_OTHER_NAME_LENGTH = 100;

/**
 * The names typed one to a line: each without the spaces round it (and with a run of spaces inside it as one space, as the server keeps it),
 * and the blank lines left out. This is what is sent as the record's `aliases`.
 */
export function namesFromText(text: string | null | undefined): readonly string[] {
  return (text ?? '')
    .split(/\r?\n/)
    .map((line) => line.trim().replace(/\s+/g, ' '))
    .filter((line) => line.length > 0);
}

/** The names a record has, one to a line, as the box they are typed in holds them. */
export function textFromNames(names: readonly string[] | null | undefined): string {
  return (names ?? []).join('\n');
}

/** At most 20 names, each at most 100 characters: what the server judges, said before anything is sent. */
export const otherNames: ValidatorFn = (control) => {
  const names = namesFromText(typeof control.value === 'string' ? control.value : '');
  if (names.length > MAX_OTHER_NAMES) {
    return { otherNamesCount: { max: MAX_OTHER_NAMES, actual: names.length } };
  }
  return names.some((name) => name.length > MAX_OTHER_NAME_LENGTH) ? { otherNameLength: { max: MAX_OTHER_NAME_LENGTH } } : null;
};

/** The words for the two ways `otherNames` can refuse. Put in the `providers` of the form that has the box. */
export const OTHER_NAMES_MESSAGES = provideValidationMessages({
  otherNamesCount: () => `There can be at most ${MAX_OTHER_NAMES} other names, one on each line.`,
  otherNameLength: () => `Each name can have at most ${MAX_OTHER_NAME_LENGTH} characters.`,
});
