/**
 * What a feature's `save` tells the form modal. The library never sees the application's own error types: the feature maps what its
 * API said to one of these.
 *
 * - `{ ok: true }` the record was saved; `value` is what the opener of the modal is given (the saved record), the form's own
 *   value if it is left out.
 * - `{ ok: false, message }` it was refused or failed; `message` is for the whole form, shown in an alert above the fields.
 * - `{ ok: false, fieldErrors }` it was refused for reasons that belong to fields (an RFC 9457 `errors` map: the name of a field
 *   in any spelling, a path such as `lines[0].quantity`, to the sentences about it). Each goes beside its field; what no field can
 *   take goes in the alert.
 */
export type FormSaveResult<T = unknown> =
  | { readonly ok: true; readonly value?: T }
  | { readonly ok: false; readonly message?: string; readonly fieldErrors?: Readonly<Record<string, readonly string[]>> };

/**
 * What `erp-form-modal` calls to save. It is written `(value: never)` so that a feature can pass a method that takes the type of its
 * own form (`(value: CompanyFormValue) => ...`) without a cast: the modal calls it with the form's raw value, which is that type.
 */
export type FormSaveHandler = (value: never) => Promise<FormSaveResult>;
