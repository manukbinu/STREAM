import type { ApiError } from '@erp/core';

/** A price has changed since the person looked: the figures are asked for again, and shown before anything is completed. */
export const PRICES_CHANGED = 'price_comparison.prices_changed';

/** Something was pointed out that the person has not said yes to. */
export const NEEDS_ACKNOWLEDGEMENT = 'price_comparison.needs_acknowledgement';

/** Something is still to be decided, or a reason is missing. */
export const NOT_READY = 'price_comparison.not_ready';

/** The RFQ has a comparison already: somebody else made it. */
export const ALREADY_THERE = 'price_comparison.already_there';

/** The codes that say the comparison has moved on since it was read: what the window shows is out of date, and is read again. */
const OUT_OF_DATE: ReadonlySet<string> = new Set([
  'conflict.stale_record',
  'price_comparison.completed',
  'price_comparison.not_completed',
  'price_comparison.line_not_found',
  'price_comparison.supplier_unavailable',
  'price_comparison.closed',
  'price_comparison.cost_sheet_submitted',
]);

export const isOutOfDate = (failure: ApiError): boolean => OUT_OF_DATE.has(failure.code);

/**
 * What a refusal says, for a person. The server's own words are made to be acted on, so they are shown as they are; only a stale row is told as what it means to whoever decided something
 * (`unsaved`): their changes did not go in.
 */
export function comparisonRefusal(failure: ApiError, unsaved = false): string {
  if (failure.code === 'conflict.stale_record') {
    return unsaved
      ? 'Somebody else changed this comparison while you had it open, so your changes were not saved. Close it and open it again to see what it says now.'
      : 'Somebody else changed this comparison after you opened it. It is shown as it is now.';
  }

  const aboutFields = Object.values(failure.fieldErrors).flat();
  return aboutFields.length > 0 ? [...new Set(aboutFields)].join(' ') : failure.message;
}
