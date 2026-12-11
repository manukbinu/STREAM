import type { FormSaveResult } from '@erp/ui';

/**
 * What the server says about a whole table (a document type that can no longer be chosen, a mistyped IBAN in one of the accounts) has no
 * field to stand beside, so it goes into the alert above the form instead of nowhere.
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
