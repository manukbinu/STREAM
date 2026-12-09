import { AbstractControl, FormArray, FormGroup } from '@angular/forms';

/** The field errors of an RFC 9457 problem details response: the name of a field (any spelling) to what is wrong with it. */
export type FieldErrors = Readonly<Record<string, readonly string[]>>;

export interface ApplyServerErrorsOptions {
  /**
   * For a field the server names differently from the form: the server's name (any case) to the path of the control that shows it,
   * such as `{ userName: 'username' }` or `{ Email: 'contact.email' }`.
   */
  readonly aliases?: Readonly<Record<string, string>>;
}

const SERVER_ERROR = 'server';

/** `Lines[0].Quantity`, `$.lines[0].quantity` and `lines.0.quantity` are the same path: ['lines', '0', 'quantity']. */
function toSegments(path: string): string[] {
  return path
    .replace(/^\$\.?/, '')
    .replace(/\[(\d+)\]/g, '.$1')
    .split('.')
    .map((segment) => segment.trim())
    .filter((segment) => segment.length > 0);
}

/** For comparing names that differ in case or in snake, kebab and camel style: `new_password` is `NewPassword`. */
const normalise = (name: string) => name.toLowerCase().replace(/[\s_-]/g, '');

function child(control: AbstractControl, segment: string): AbstractControl | null {
  if (control instanceof FormArray) {
    return /^\d+$/.test(segment) ? (control.controls[Number(segment)] ?? null) : null;
  }

  if (control instanceof FormGroup) {
    const names = Object.keys(control.controls);
    const name =
      names.find((candidate) => candidate === segment) ??
      names.find((candidate) => candidate.toLowerCase() === segment.toLowerCase()) ??
      names.find((candidate) => normalise(candidate) === normalise(segment));
    return name === undefined ? null : control.controls[name];
  }

  return null;
}

function walk(root: AbstractControl, segments: readonly string[]): AbstractControl | null {
  let current: AbstractControl | null = root;
  for (const segment of segments) {
    current = child(current, segment);
    if (current === null) {
      return null;
    }
  }
  return segments.length > 0 ? current : null;
}

/**
 * The control a server field name stands for. The server may wrap the field in the name of the request it read (`settings.theme.mode`
 * when the form is `{ theme: { mode } }`), so when the whole path is not found the first segment is dropped and the rest tried.
 * Only a control that holds a value counts, not a group or an array.
 */
function find(form: AbstractControl, key: string, aliases: ReadonlyMap<string, string>): AbstractControl | null {
  const segments = toSegments(aliases.get(normalise(toSegments(key).join('.'))) ?? key);
  const found = walk(form, segments) ?? (segments.length > 1 ? walk(form, segments.slice(1)) : null);
  return found instanceof FormGroup || found instanceof FormArray ? null : found;
}

/** Takes the server's verdict off every control it was put on, keeping whatever the form's own validators say. */
function clearServerErrors(control: AbstractControl): void {
  if (control instanceof FormGroup) {
    Object.values(control.controls).forEach(clearServerErrors);
  } else if (control instanceof FormArray) {
    control.controls.forEach(clearServerErrors);
  }

  const errors = control.errors;
  if (errors !== null && Object.hasOwn(errors, SERVER_ERROR)) {
    const rest = { ...errors };
    delete rest[SERVER_ERROR];
    control.setErrors(Object.keys(rest).length > 0 ? rest : null);
  }
}

/**
 * Puts what the server said about each field on the field, for a form whose save came back as a 400 with a map of field errors:
 *
 * ```ts
 * const unplaced = applyServerErrors(this.form, problem.errors);   // { NewPassword: ['Too short.'], 'lines[0].quantity': ['Must be positive.'] }
 * ```
 *
 * Each message becomes the control's `server` error, which the control shows as it is, and the control is marked touched so that it
 * shows it at once. The error goes away by itself the next time the control's value changes (Angular validates the control again,
 * and the server is not a validator). Names match without regard to case, in dotted and indexed paths (`lines[0].quantity`).
 *
 * It returns the messages it could not place (a field the form does not have, a message for the whole request, a disabled field), for
 * an `erp-alert`. Calling it again replaces the server's earlier verdict, so `applyServerErrors(form, {})` clears it.
 */
export function applyServerErrors(form: AbstractControl, fieldErrors: FieldErrors | null | undefined, options: ApplyServerErrorsOptions = {}): string[] {
  clearServerErrors(form);

  const aliases = new Map(Object.entries(options.aliases ?? {}).map(([server, path]) => [normalise(toSegments(server).join('.')), path] as const));
  const unplaced: string[] = [];

  for (const [key, messages] of Object.entries(fieldErrors ?? {})) {
    const texts = messages.map((message) => message.trim()).filter((message) => message.length > 0);
    if (texts.length === 0) {
      continue;
    }

    const control = find(form, key, aliases);
    if (control === null || control.disabled) {
      unplaced.push(...texts);
      continue;
    }

    control.setErrors({ ...control.errors, [SERVER_ERROR]: texts.join(' ') });
    control.markAsTouched();
  }

  return unplaced;
}
