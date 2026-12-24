import type { ApiError } from '@erp/core';
import { formatDate, type AlertTone } from '@erp/ui';
import { moment } from '../supplier-quotations/quotation-models';
import type { ProposalDetail } from './proposal-models';

/** The approved prices, or what is offered, are something else than what the person was looking at: they are asked for again, and shown before anything goes out. */
export const PRICES_CHANGED = 'proposal.prices_changed';

/** Something has to be put right before it can go to the customer. */
export const NOT_READY = 'proposal.not_ready';

/** There is something the person has to have read, and said yes to, before it goes: the server's words say what. */
export const NEEDS_ACKNOWLEDGEMENT = 'proposal.needs_acknowledgement';

/** The RFQ has a proposal already: somebody else made it. */
export const ALREADY_THERE = 'proposal.already_there';

/** The code of the one problem that is not put right in this window: the prices are the cost sheet's, and that one is not approved. */
export const COST_SHEET_OPEN = 'cost_sheet_open';

/** The codes that say the proposal has moved on since it was read: what the window shows is out of date, and is read again. */
const OUT_OF_DATE: ReadonlySet<string> = new Set([
  'conflict.stale_record',
  'proposal.not_changeable',
  'proposal.closed',
  'proposal.not_closed',
  'proposal.not_sent',
  'proposal.already_sent',
  'proposal.being_sent',
  'proposal.revision_stays',
  'proposal.version_not_found',
  'proposal.item_not_found',
  'proposal.file_stays',
]);

export const isOutOfDate = (failure: ApiError): boolean => OUT_OF_DATE.has(failure.code);

/** The mail service was asked: what the person entered is saved by then, whatever came of it. */
export const wasTried = (failure: ApiError): boolean => failure.code.startsWith('mail.');

/**
 * What a refusal says, for a person. The server's own words are made to be acted on, so they are shown as they are; only a stale row is told as what it means to whoever entered something
 * (`unsaved`): their changes did not go in.
 */
export function proposalRefusal(failure: ApiError, unsaved = false): string {
  if (failure.code === 'conflict.stale_record') {
    return unsaved
      ? 'Somebody else changed this proposal while you had it open, so your changes were not saved. Close it and open it again to see what it says now.'
      : 'Somebody else changed this proposal after you opened it. It is shown as it is now.';
  }

  return failure.message;
}

type Decided = Pick<ProposalDetail, 'status' | 'customerOrderNumber' | 'customerOrderDate' | 'notAcceptedReason' | 'reopenReason' | 'decidedAt' | 'decidedByName'>;

/** How a proposal ended, or why it was opened again after that, in a sentence. Nothing for one that has not ended yet. */
export function outcomeNote(proposal: Decided): { readonly tone: AlertTone; readonly words: string } | null {
  const when = proposal.decidedAt === null ? '' : ` on ${moment(proposal.decidedAt)}`;
  const who = proposal.decidedByName === null ? '' : ` by ${proposal.decidedByName}`;
  const locked = 'The price comparison, the cost sheet and the proposal stay as they are.';

  switch (proposal.status) {
    case 'finalised': {
      const { customerOrderNumber: number, customerOrderDate: day } = proposal;
      const order = number === null && day === null ? '' : ` The customer's order: ${[number, day === null ? null : `of ${formatDate(day)}`].filter(Boolean).join(' ')}.`;
      return { tone: 'success', words: `Finalised${when}${who}.${order} ${locked}` };
    }
    case 'not_accepted':
      return { tone: 'warning', words: `Marked as not accepted${when}${who}${proposal.notAcceptedReason === null ? '.' : `: ${ended(proposal.notAcceptedReason)}`} ${locked}` };
    default:
      return proposal.reopenReason === null ? null : { tone: 'info', words: `Reopened${when}${who}: ${ended(proposal.reopenReason)}` };
  }
}

/** What a person wrote, as a sentence that another can follow. */
const ended = (text: string): string => (/[.!?…]$/.test(text.trim()) ? text.trim() : `${text.trim()}.`);
