import type { ApiError } from '@erp/core';

/** The codes that say the quotation has moved on since it was read: what the window shows is out of date, and is read again. */
const OUT_OF_DATE: ReadonlySet<string> = new Set([
  'conflict.stale_record',
  'supplier_quotation.newer_version',
  'supplier_quotation.not_the_latest',
  'supplier_quotation.version_stays',
  'supplier_quotation.version_not_found',
  'supplier_quotation.revision_stays',
  'supplier_quotation.no_prices',
  'supplier_quotation.supplier_already_chosen',
]);

/** Something the person must say yes to first: what would be sent names the customer. The server's words say where. */
export const NEEDS_ACKNOWLEDGEMENT = 'supplier_quotation.needs_acknowledgement';

/** The supplier that was chosen has a quotation for the RFQ already: the mails can move there, after a yes. */
export const SUPPLIER_HAS_ONE = 'supplier_quotation.supplier_has_one';

export const isOutOfDate = (failure: ApiError): boolean => OUT_OF_DATE.has(failure.code);

/**
 * What a refusal says, for a person. The server's own words are made to be acted on, so they are shown as they are; only a stale row is told as what it means to whoever typed something
 * (`unsaved`): their changes did not go in.
 */
export function quotationRefusal(failure: ApiError, unsaved = false): string {
  if (failure.code === 'conflict.stale_record') {
    return unsaved
      ? 'Somebody else changed these answers while you had them open, so yours were not saved. Close the quotation and open it again to see what it says now.'
      : 'Somebody else changed this quotation after you opened it. It is shown as it is now.';
  }

  const aboutFields = Object.values(failure.fieldErrors).flat();
  return aboutFields.length > 0 ? [...new Set(aboutFields)].join(' ') : failure.message;
}
