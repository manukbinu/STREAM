import { ApiError, mailFailureText, needsMailSetup } from '@erp/core';

/** What the Suppliers tab says when something it asked for was refused, and what it does about it. */
export interface EnquiryFailure {
  /** In words to act on. */
  readonly text: string;
  /** The way on is the person's own mail (Settings, Mail): a link is offered. */
  readonly setup: boolean;
  /** What the tab shows is out of date (somebody changed the RFQ, or the suppliers, since it was read): it is read again. */
  readonly reload: boolean;
}

/**
 * The codes of the enquiries that are said in the tab's own words. The ones that are not here carry words from the server that already say what to do (the
 * RFQ number is in them, and no supplier's name or address ever is), so they are shown as they are.
 */
const WORDS: Readonly<Record<string, string>> = {
  'rfq_enquiry.needs_acknowledgement': 'This enquiry names the customer. Look at where, and confirm when you send it.',
  'rfq_enquiry.being_sent': 'This enquiry is being sent right now. Check again in a moment.',
  'rfq_enquiry.already_sent': 'This enquiry has already been sent.',
  'rfq_enquiry.locked': 'This enquiry has been sent or is being sent, so it cannot be changed.',
  'rfq_enquiry.no_recipient': 'This supplier has no email address on record. Ask whoever keeps the suppliers to add one.',
  'rfq_enquiry.supplier_unavailable': 'This supplier can no longer be asked: it has been switched off or removed.',
  'rfq_enquiry.not_found': 'That enquiry was not found. The suppliers are shown again as they are now.',
  'rfq_enquiry.line_not_supplied': 'A supplier is no longer offered for one of its lines. The suppliers are shown again as they are now: choose again.',
  'rfq_enquiry.supplier_not_offered': 'A supplier can no longer be asked about this RFQ. The suppliers are shown again as they are now: choose again.',
  'rfq_enquiry.unknown_format': 'Choose Excel or PDF.',
  'rfq.not_open_for_enquiries': 'This RFQ is not open for enquiries now. It is shown again as it is.',
};

/** What a refusal about an enquiry means for what the tab shows: the suppliers or the RFQ moved under it. */
const OUT_OF_DATE: readonly string[] = [
  'rfq_enquiry.being_sent',
  'rfq_enquiry.already_sent',
  'rfq_enquiry.locked',
  'rfq_enquiry.no_recipient',
  'rfq_enquiry.supplier_unavailable',
  'rfq_enquiry.not_found',
  'rfq_enquiry.line_not_supplied',
  'rfq_enquiry.supplier_not_offered',
  'rfq.not_open_for_enquiries',
];

/** Said when somebody changed the RFQ since the tab was read. */
export const STALE_ENQUIRY_WORDS = 'The RFQ was changed since this tab was read. It is shown again as it is now: look at it, then try again.';

/** The code that says the customer is named in what would be sent, and wants the person's word. */
export const NEEDS_ACKNOWLEDGEMENT = 'rfq_enquiry.needs_acknowledgement';

/** Turns a refusal into the words the person reads, and says whether the link to Settings, Mail goes with them and whether the tab is read again. */
export function enquiryFailure(error: unknown): EnquiryFailure {
  const failure = ApiError.from(error);
  if (failure.code === 'conflict.stale_record') {
    return { text: STALE_ENQUIRY_WORDS, setup: false, reload: true };
  }

  if (failure.code.startsWith('mail.')) {
    return { text: mailFailureText(failure), setup: needsMailSetup(failure), reload: false };
  }

  return { text: WORDS[failure.code] ?? failure.message, setup: false, reload: OUT_OF_DATE.includes(failure.code) };
}
