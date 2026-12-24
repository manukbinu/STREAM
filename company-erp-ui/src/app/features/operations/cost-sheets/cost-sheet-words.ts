import type { ApiError } from '@erp/core';
import type { AlertTone } from '@erp/ui';
import { moment } from '../supplier-quotations/quotation-models';
import type { CostSheetDetail } from './cost-sheet-models';

/** The price comparison, or a rate, says something else than what the person was looking at: the figures are asked for again, and shown before anything is submitted. */
export const COSTS_CHANGED = 'cost_sheet.costs_changed';

/** Something has to be put right before the sheet can be submitted. */
export const NOT_READY = 'cost_sheet.not_ready';

/** The RFQ has a cost sheet already: somebody else made it. */
export const ALREADY_THERE = 'cost_sheet.already_there';

/** The codes that say the cost sheet has moved on since it was read: what the window shows is out of date, and is read again. */
const OUT_OF_DATE: ReadonlySet<string> = new Set([
  'conflict.stale_record',
  'cost_sheet.not_changeable',
  'cost_sheet.not_waiting_for_approval',
  'cost_sheet.not_submitted',
  'cost_sheet.item_not_found',
  'cost_sheet.closed',
  'cost_sheet.proposal_sent',
]);

export const isOutOfDate = (failure: ApiError): boolean => OUT_OF_DATE.has(failure.code);

/**
 * What a refusal says, for a person. The server's own words are made to be acted on, so they are shown as they are; only a stale row is told as what it means to whoever entered something
 * (`unsaved`): their changes did not go in.
 */
export function costSheetRefusal(failure: ApiError, unsaved = false): string {
  if (failure.code === 'conflict.stale_record') {
    return unsaved
      ? 'Somebody else changed this cost sheet while you had it open, so your changes were not saved. Close it and open it again to see what it says now.'
      : 'Somebody else changed this cost sheet after you opened it. It is shown as it is now.';
  }

  return failure.message;
}

/** Where a cost sheet stands in the approval, in a sentence: who it is waiting for, who sent it back and why, who approved it. Nothing for a draft: nobody is asked about it. */
export function approvalNote(
  sheet: Pick<CostSheetDetail, 'status' | 'approverRoleName' | 'returnReason' | 'statusChangedAt' | 'statusChangedByName'>,
): { readonly tone: AlertTone; readonly words: string } | null {
  const when = sheet.statusChangedAt === null ? '' : ` on ${moment(sheet.statusChangedAt)}`;
  const who = sheet.statusChangedByName;

  switch (sheet.status) {
    case 'submitted':
      return { tone: 'info', words: `Waiting for approval by ${sheet.approverRoleName ?? 'the role that approves cost sheets'}.${who === null ? '' : ` Submitted by ${who}${when}.`}` };
    case 'returned':
      return { tone: 'warning', words: `Returned by ${who ?? 'an approver'}${when}${sheet.returnReason === null ? '.' : `: ${sheet.returnReason}`}` };
    case 'approved':
      return { tone: 'success', words: `Approved by ${who ?? 'an approver'}${when}.` };
    case 'finalised':
      return { tone: 'success', words: 'Its proposal is finalised, so it is locked.' };
    case 'not_accepted':
      return { tone: 'warning', words: 'The customer did not accept its proposal, so it is locked.' };
    default:
      return null;
  }
}
