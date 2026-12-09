import { HttpErrorResponse } from '@angular/common/http';

/** What the application says when the server gave nothing better. Short, in plain words, and never blames the person. */
const FALLBACK_MESSAGES = {
  network: 'The server cannot be reached. Check your connection and try again.',
  unauthorized: 'Your session has ended. Sign in again.',
  forbidden: 'You do not have permission to do this.',
  notFound: 'That could not be found. It may have been removed.',
  conflict: 'Someone else changed this at the same time. Reload and try again.',
  rateLimited: 'Too many attempts. Wait a moment and try again.',
  server: 'Something went wrong on our side. Try again in a moment.',
  other: 'That did not work. Try again.',
} as const;

/** Field messages by field name, as an RFC 9457 validation problem delivers them. */
export type FieldErrors = Readonly<Record<string, readonly string[]>>;

/**
 * Every failed call to the API arrives as one of these (the HTTP interceptor converts it), so a screen handles one error type with a
 * stable `code` to switch on, instead of `HttpErrorResponse` with its transport details.
 *
 *  - `code`      the stable machine-readable code (`auth.invalid_credentials`, `rate_limited`, ...); `network_error` when there was no answer.
 *  - `message`   fit to show a person: the server's own `detail` when it sent one, else a short fallback.
 *  - `fieldErrors` per-field messages of a validation problem (400), for `applyServerErrors`.
 *  - `correlationId` ties the failure to the server's logs; show it where someone may report the problem.
 */
export class ApiError extends Error {
  override readonly name = 'ApiError';

  constructor(
    /** The HTTP status, or 0 when the server could not be reached. */
    readonly status: number,
    readonly code: string,
    message: string,
    readonly fieldErrors: FieldErrors = {},
    readonly correlationId?: string,
    /** From `Retry-After`: how long to wait before trying again. */
    readonly retryAfterSeconds?: number,
  ) {
    super(message);
  }

  get isNetworkFailure(): boolean {
    return this.status === 0;
  }

  get isUnauthorized(): boolean {
    return this.status === 401;
  }

  get isForbidden(): boolean {
    return this.status === 403;
  }

  get isValidation(): boolean {
    return this.status === 400 && Object.keys(this.fieldErrors).length > 0;
  }

  /** A failure of the server rather than of the request: retrying later may work. */
  get isServerFailure(): boolean {
    return this.status >= 500;
  }

  /** Turns whatever a failed HTTP call threw into an `ApiError`. An `ApiError` is returned as it is. */
  static from(error: unknown, fallbackCorrelationId?: string): ApiError {
    if (error instanceof ApiError) {
      return error;
    }

    if (!(error instanceof HttpErrorResponse)) {
      return new ApiError(0, 'unexpected_error', FALLBACK_MESSAGES.other, {}, fallbackCorrelationId);
    }

    if (error.status === 0) {
      return new ApiError(0, 'network_error', FALLBACK_MESSAGES.network, {}, fallbackCorrelationId);
    }

    const body = isRecord(error.error) ? error.error : {};
    const code = typeof body['code'] === 'string' ? body['code'] : defaultCode(error.status);
    const detail = typeof body['detail'] === 'string' && body['detail'].length > 0 ? body['detail'] : undefined;
    const correlationId =
      stringOrUndefined(body['correlationId']) ?? error.headers?.get('X-Correlation-Id') ?? fallbackCorrelationId;

    return new ApiError(
      error.status,
      code,
      detail ?? fallbackMessage(error.status),
      readFieldErrors(body['errors']),
      correlationId,
      readRetryAfter(error),
    );
  }
}

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value);

const stringOrUndefined = (value: unknown): string | undefined => (typeof value === 'string' && value.length > 0 ? value : undefined);

function readFieldErrors(value: unknown): FieldErrors {
  if (!isRecord(value)) {
    return {};
  }

  const result: Record<string, readonly string[]> = {};
  for (const [field, messages] of Object.entries(value)) {
    const list = Array.isArray(messages) ? messages.filter((message): message is string => typeof message === 'string') : [];
    if (list.length > 0) {
      result[field] = list;
    }
  }
  return result;
}

function readRetryAfter(error: HttpErrorResponse): number | undefined {
  const seconds = Number(error.headers?.get('Retry-After'));
  return Number.isFinite(seconds) && seconds > 0 ? seconds : undefined;
}

function defaultCode(status: number): string {
  switch (status) {
    case 400:
      return 'bad_request';
    case 401:
      return 'unauthorized';
    case 403:
      return 'forbidden';
    case 404:
      return 'not_found';
    case 409:
      return 'conflict';
    case 422:
      return 'business_rule_violation';
    case 429:
      return 'rate_limited';
    default:
      return status >= 500 ? 'internal_error' : 'error';
  }
}

function fallbackMessage(status: number): string {
  switch (status) {
    case 401:
      return FALLBACK_MESSAGES.unauthorized;
    case 403:
      return FALLBACK_MESSAGES.forbidden;
    case 404:
      return FALLBACK_MESSAGES.notFound;
    case 409:
      return FALLBACK_MESSAGES.conflict;
    case 429:
      return FALLBACK_MESSAGES.rateLimited;
    default:
      return status >= 500 ? FALLBACK_MESSAGES.server : FALLBACK_MESSAGES.other;
  }
}
