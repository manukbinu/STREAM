import { numberAttribute } from '@angular/core';

// The small things the data components do with numbers and with the library's words (`UI_TEXT`).

/**
 * An input transform for a count: a whole number at or above `minimum`. Whatever else is written there (nothing, text, a fraction that
 * rounds below it) is `fallback`, so a template that binds `"abc"` or `NaN` gets a component that works, not one that does not.
 */
export function wholeNumber(fallback: number, minimum: number): (value: unknown) => number {
  return (value) => {
    const number = Math.trunc(numberAttribute(value, Number.NaN));
    return Number.isFinite(number) && number >= minimum ? number : fallback;
  };
}

/**
 * Puts values into a sentence of `UI_TEXT`: `fillText('{start}–{end} of {total}', { start: 1, end: 25, total: 132 })`. A name that is not
 * given stays as it is written, so a mistake shows on the page instead of as an empty gap.
 */
export function fillText(template: string, values: Readonly<Record<string, string | number>>): string {
  return template.replace(/\{(\w+)\}/g, (placeholder: string, name: string) => (Object.hasOwn(values, name) ? String(values[name]) : placeholder));
}

/** A whole number written for the person's language (`1,132`), by the locale the application runs in. */
export function formatCount(value: number, locale: string): string {
  try {
    return new Intl.NumberFormat(locale).format(value);
  } catch {
    // A locale the browser does not know: the number as it is, which is still right.
    return String(value);
  }
}
