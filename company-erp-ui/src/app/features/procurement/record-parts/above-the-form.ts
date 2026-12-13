import type { FormSaveResult } from '@erp/ui';

/**
 * What the server says about a whole table (a customer's number that another item already has, a number listed twice) has no field to stand
 * beside, so it goes into the alert above the form instead of nowhere.
 */
export function sayAboveTheForm<T>(result: FormSaveResult<T>, tables: readonly string[]): FormSaveResult<T> {
  if (result.ok || result.fieldErrors === undefined) {
    return result;
  }

  const said = tables.flatMap((name) => result.fieldErrors?.[name] ?? []);
  if (said.length === 0) {
    return result;
  }

  const fieldErrors = Object.fromEntries(Object.entries(result.fieldErrors).filter(([name]) => !tables.includes(name)));
  return { ok: false, message: said.join(' '), fieldErrors };
}
