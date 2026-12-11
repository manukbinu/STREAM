import { ApiError } from '@erp/core';

/** Why the server would not take a file, in its own words. */
export function fileRefusal(error: unknown): string {
  const failure = ApiError.from(error);
  return failure.fieldErrors['file']?.[0] ?? failure.message;
}
