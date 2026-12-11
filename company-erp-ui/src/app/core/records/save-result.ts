import { ApiError } from '../http/api-error';
import type { FormSaveResult } from '@erp/ui';
import { firstValueFrom, type Observable } from 'rxjs';

/**
 * Runs a call that saves a record and tells the form modal what came of it. The modal does the rest: the toast, the close, the server's
 * field errors beside their fields and everything else in an alert above the form.
 *
 * `fieldFor` names the field a refusal belongs to when the server gives only a code (`company.code_taken` belongs to `code`), so that the
 * words appear beside it.
 */
export async function saveRecord<T>(call: Observable<T>, fieldFor: Readonly<Record<string, string>> = {}): Promise<FormSaveResult<T>> {
  try {
    return { ok: true, value: await firstValueFrom(call) };
  } catch (error) {
    const failure = ApiError.from(error);
    const field = fieldFor[failure.code];
    const fieldErrors = Object.keys(failure.fieldErrors).length > 0 ? failure.fieldErrors : field === undefined ? undefined : { [field]: [failure.message] };
    // Words for a field go beside the field; the alert is for what no field can take.
    return fieldErrors === undefined ? { ok: false, message: failure.message } : { ok: false, fieldErrors };
  }
}

/** What a text field sends: nothing at all (null) for blank, the trimmed text otherwise. */
export const textOrNull = (value: string | null | undefined): string | null => {
  const trimmed = value?.trim() ?? '';
  return trimmed.length > 0 ? trimmed : null;
};
