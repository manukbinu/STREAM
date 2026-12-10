import { InjectionToken, inject, type Provider } from '@angular/core';
import type { ValidationErrors } from '@angular/forms';
import { formatDate } from '../date-picker/dates';

/** What a message may mention about the control it is for. */
export interface ValidationMessageContext {
  /** The control's label (or its accessible name), when it has one: "Password is required." */
  readonly label: string | undefined;
}

/**
 * The words for one error key. `error` is what the validator returned under that key (`{ requiredLength: 8, actualLength: 3 }` for
 * `minlength`, `true` for `required`, the server's message for `server`).
 */
export type ValidationMessage = (error: unknown, context: ValidationMessageContext) => string;

/** Error key to message. The order of the keys is the order the messages are shown in. */
export type ValidationMessages = Readonly<Record<string, ValidationMessage>>;

/** The key whose message is used for an error the registry has no words for. It is never matched against a validator. */
export const FALLBACK_MESSAGE_KEY = '*';

/** Reads `name` from a validator's error object, as a number. */
function numberOf(error: unknown, name: string): number | undefined {
  const value = (error as Record<string, unknown> | null)?.[name];
  return typeof value === 'number' ? value : undefined;
}

const characters = (count: number | undefined) => `${count ?? 0} character${count === 1 ? '' : 's'}`;

/** Reads `name` from a validator's error object, as the text of a date (`yyyy-MM-dd`), or nothing. */
const dateOf = (error: unknown, name: string): string | undefined => {
  const value = (error as Record<string, unknown> | null)?.[name];
  return typeof value === 'string' && value !== '' ? value : undefined;
};

/** What a date that is outside its limits is told: both ends when there are both, and the one end there is otherwise. */
function dateRangeMessage(error: unknown): string {
  const min = dateOf(error, 'min');
  const max = dateOf(error, 'max');
  if (min !== undefined && max !== undefined) {
    return `Choose a date from ${formatDate(min)} to ${formatDate(max)}.`;
  }
  return min !== undefined ? `Choose a date on or after ${formatDate(min)}.` : max !== undefined ? `Choose a date on or before ${formatDate(max)}.` : 'Choose a date within the allowed range.';
}

/** English, for the validators Angular ships and for the keys of this library (`mismatch`, `server`). */
export const DEFAULT_VALIDATION_MESSAGES: ValidationMessages = {
  required: (_error, { label }) => (label ? `${label} is required.` : 'This field is required.'),
  email: () => 'Enter a valid email address.',
  minlength: (error, { label }) =>
    label ? `${label} must be at least ${characters(numberOf(error, 'requiredLength'))}.` : `Enter at least ${characters(numberOf(error, 'requiredLength'))}.`,
  maxlength: (error, { label }) =>
    label ? `${label} must be at most ${characters(numberOf(error, 'requiredLength'))}.` : `Enter at most ${characters(numberOf(error, 'requiredLength'))}.`,
  min: (error, { label }) => `${label ?? 'The value'} must be at least ${numberOf(error, 'min')}.`,
  max: (error, { label }) => `${label ?? 'The value'} must be at most ${numberOf(error, 'max')}.`,
  pattern: (_error, { label }) => (label ? `${label} is not in the expected format.` : 'The format is not valid.'),
  // The date picker: what was typed is not a date (`date`), or is a date outside what the field allows (`dateRange`, with its `min` and `max`).
  date: () => 'Enter a valid date.',
  dateRange: (error) => dateRangeMessage(error),
  // The date range picker: its first day is after its last.
  dateOrder: () => 'The first day must not be after the last day.',
  // The colour picker: what was typed is not a colour (six hex digits), and the image upload: the image that was chosen cannot be used (the error is the words).
  color: () => 'Enter a colour as six hex digits, like #2563eb.',
  image: (error) => (typeof error === 'string' ? error : 'This image cannot be used.'),
  // For a confirm-password validator: `{ mismatch: true }` on the confirmation field.
  mismatch: () => 'The values do not match.',
  // `applyServerErrors` puts the server's own sentence here, and it is shown as it is.
  server: (error) => (typeof error === 'string' ? error : String(error)),
  [FALLBACK_MESSAGE_KEY]: () => 'This value is not valid.',
};

/**
 * The central registry of validation messages, which a control looks its errors up in. The default is English; a feature or the
 * application adds or replaces messages with `provideValidationMessages`.
 */
export const VALIDATION_MESSAGES = new InjectionToken<ValidationMessages>('VALIDATION_MESSAGES', {
  factory: () => DEFAULT_VALIDATION_MESSAGES,
});

/**
 * Adds messages to the registry, or replaces them, for everything below where it is provided (the application, a route, a component).
 * The keys of the registry above are kept; a new key goes after them.
 *
 * ```ts
 * providers: [provideValidationMessages({ required: (_e, { label }) => `${label ?? 'This'} cannot be empty.`, taxNumber: () => 'Not a valid tax number.' })]
 * ```
 */
export function provideValidationMessages(extra: ValidationMessages): Provider {
  return {
    provide: VALIDATION_MESSAGES,
    // Optional, because at the root there is nothing above to ask: the defaults are the starting point there.
    useFactory: (): ValidationMessages => ({ ...(inject(VALIDATION_MESSAGES, { skipSelf: true, optional: true }) ?? DEFAULT_VALIDATION_MESSAGES), ...extra }),
  };
}

/**
 * The messages for the errors a control has, one per error key, in the order of the registry; errors the registry has no words for
 * are covered by one generic message at the end. Returns nothing for a valid control.
 */
export function describeErrors(errors: ValidationErrors | null, registry: ValidationMessages, context: ValidationMessageContext): string[] {
  if (errors === null) {
    return [];
  }

  const messages: string[] = [];
  for (const key of Object.keys(registry)) {
    if (key !== FALLBACK_MESSAGE_KEY && Object.hasOwn(errors, key)) {
      messages.push(registry[key](errors[key], context));
    }
  }

  const unknown = Object.keys(errors).some((key) => key === FALLBACK_MESSAGE_KEY || !Object.hasOwn(registry, key));
  if (unknown) {
    messages.push((registry[FALLBACK_MESSAGE_KEY] ?? DEFAULT_VALIDATION_MESSAGES[FALLBACK_MESSAGE_KEY])(errors, context));
  }

  // Two keys can be worded alike (a custom key and `server`); say it once.
  return [...new Set(messages)];
}
