import { ApiError } from '@erp/core';
import type { FormSaveResult } from '@erp/ui';
import { firstValueFrom, type Observable } from 'rxjs';

/**
 * Where a refusal belongs when the server gives only its code. The server puts these on their fields itself (`fieldErrors` on `startDate`, `endDate`
 * or `code`, where they apply); this is for the answer that has the code and the words and no field, so that the words still land beside the date.
 */
export const FINANCIAL_FIELDS: Readonly<Record<string, string>> = {
  'financial.code_taken': 'code',
  'financial.year_overlap': 'startDate',
  'financial.period_overlap': 'startDate',
  'financial.not_in_year': 'startDate',
};

export const STALE_RECORD = 'conflict.stale_record';

export interface SaveFinancialOptions {
  /** More codes that belong to a field, besides `FINANCIAL_FIELDS`. */
  readonly fieldFor?: Readonly<Record<string, string>>;
  /**
   * Someone else changed the record since it was opened (`conflict.stale_record`): the screen opens it again as it is now. The words the form shows
   * meanwhile say so.
   */
  readonly onStale: (failure: ApiError) => void;
}

/**
 * Runs a call that saves a financial year or period and tells the form modal what came of it (`saveRecord`, which the other screens use), with what
 * is particular to these records:
 *
 *  - a refusal of the server (`financial.*`) goes beside the field it is about, or in the alert above the form when it has no field, and the modal
 *    stays open with what was typed;
 *  - a record that was changed by someone else is not saved over: the screen is told, and opens the record again with the new version.
 */
export async function saveFinancial<T>(call: Observable<T>, options: SaveFinancialOptions): Promise<FormSaveResult<T>> {
  try {
    return { ok: true, value: await firstValueFrom(call) };
  } catch (error) {
    const failure = ApiError.from(error);

    if (failure.code === STALE_RECORD) {
      options.onStale(failure);
      return { ok: false, message: 'Someone else changed this record while you were editing it. The latest version is being opened.' };
    }

    const field = { ...FINANCIAL_FIELDS, ...options.fieldFor }[failure.code];
    const fieldErrors = Object.keys(failure.fieldErrors).length > 0 ? failure.fieldErrors : field === undefined ? undefined : { [field]: [failure.message] };
    // Words for a field go beside the field; the alert is for what no field can take.
    return fieldErrors === undefined ? { ok: false, message: failure.message } : { ok: false, fieldErrors };
  }
}
