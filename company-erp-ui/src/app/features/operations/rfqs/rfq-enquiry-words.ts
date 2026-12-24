import { ApiError } from '@erp/core';

/** What the Suppliers tab says when something it asked for was refused, and what it does about it. */
export interface EnquiryFailure {
  /** In words to act on. */
  readonly text: string;
  /** The company's mailbox cannot send at all: the next supplier would be refused the same. */
  readonly stops: boolean;
  /** What the tab shows is out of date (somebody changed the RFQ, or the suppliers, since it was read): it is read again. */
  readonly reload: boolean;
}

/**
 * The codes of the enquiries that are said in the tab's own words. The ones that are not here carry words from the server that already say what to do (the RFQ number is in them, or what is
 * wrong with the company's mailbox and who can put it right, and never an email address), so they are shown as they are.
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
  'rfq_enquiry.already_sent',
  'rfq_enquiry.locked',
  'rfq_enquiry.no_recipient',
  'rfq_enquiry.supplier_unavailable',
  'rfq_enquiry.not_found',
  'rfq_enquiry.line_not_supplied',
  'rfq_enquiry.supplier_not_offered',
  'rfq.not_open_for_enquiries',
];

/**
 * The codes that say that nobody knows yet whether a mail has gone: it is being sent, or the mail service was asked and its answer did not come. It stays on its way until somebody asks again, which finds
 * out and does not send it twice.
 */
const OUTCOME_UNKNOWN: readonly string[] = ['mail.in_progress', 'mail.no_answer', 'rfq_enquiry.being_sent', 'supplier_quotation.being_sent', 'proposal.being_sent'];

/** Whether the mail may have gone all the same: then it is not said to have failed. */
export const mayHaveGone = (failure: ApiError): boolean => OUTCOME_UNKNOWN.includes(failure.code);

/** Said when somebody changed the RFQ since the tab was read. */
export const STALE_ENQUIRY_WORDS = 'The RFQ was changed since this tab was read. It is shown again as it is now: look at it, then try again.';

/** The code that says the customer is named in what would be sent, and wants the person's word. */
export const NEEDS_ACKNOWLEDGEMENT = 'rfq_enquiry.needs_acknowledgement';

/** The codes that say that the company's mailbox cannot send anything, to nobody: it is not set up, its saved password cannot be read, or the mail service does not answer. */
const MAILBOX_CANNOT_SEND: readonly string[] = ['mail.not_configured', 'mail.sender_not_configured', 'mail.secret_unreadable', 'mail.unavailable'];

/** Said of a supplier that was not tried, because the one before it showed that nothing can be sent. */
export const NOT_TRIED_WORDS = "Not tried: the company's mailbox cannot send now.";

/** Whether a refusal means that nothing can be sent now, whoever it is for: what is left of a run is not tried. */
export const nothingCanBeSent = (failure: ApiError): boolean => MAILBOX_CANNOT_SEND.includes(failure.code);

/** Turns a refusal into the words the person reads, and says whether a run goes on after it and whether the tab is read again. */
export function enquiryFailure(error: unknown): EnquiryFailure {
  const failure = ApiError.from(error);
  if (failure.code === 'conflict.stale_record') {
    return { text: STALE_ENQUIRY_WORDS, stops: false, reload: true };
  }

  return { text: WORDS[failure.code] ?? failure.message, stops: nothingCanBeSent(failure), reload: OUT_OF_DATE.includes(failure.code) || mayHaveGone(failure) };
}
