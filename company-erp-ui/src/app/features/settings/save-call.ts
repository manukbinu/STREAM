import { ApiError } from '@erp/core';
import type { FormSaveResult } from '@erp/ui';
import { firstValueFrom, type Observable } from 'rxjs';

/**
 * Runs a call that saves something and tells the form modal what came of it: the modal does the rest (the toast, the close, the server's field errors
 * beside their fields, and everything else in an alert above the form). `fieldFor` names the field a refusal belongs to when the server gives only a code
 * (`theme.name_taken` belongs to `name`), so that the words appear beside it.
 */
export async function saveCall<T>(call: Observable<T>, fieldFor: Readonly<Record<string, string>> = {}): Promise<FormSaveResult<T>> {
  try {
    return { ok: true, value: await firstValueFrom(call) };
  } catch (error) {
    const failure = ApiError.from(error);
    const field = fieldFor[failure.code];
    const fieldErrors = Object.keys(failure.fieldErrors).length > 0 ? failure.fieldErrors : field === undefined ? undefined : { [field]: [failure.message] };
    return fieldErrors === undefined ? { ok: false, message: failure.message } : { ok: false, fieldErrors };
  }
}
