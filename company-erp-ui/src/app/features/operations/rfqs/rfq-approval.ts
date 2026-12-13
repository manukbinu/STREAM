import { ApiError } from '@erp/core';
import { formatInstant, toInstant } from '@erp/ui';
import type { RfqDetail } from './rfq-models';

/** A moment as the person reads it, in their own time. */
export function instant(value: string): string {
  const moment = toInstant(value);
  return moment === null ? value : formatInstant(moment, { style: 'long' });
}

/**
 * Where an RFQ stands in the approval, in a sentence: who it is waiting for, who sent it back and why, who approved it. Nothing for a draft that was
 * never submitted, and nothing once it has gone to the suppliers (that is another stage's to say).
 */
export function approvalNote(rfq: Pick<RfqDetail, 'status' | 'approverRoleName' | 'returnReason' | 'statusChangedAt' | 'statusChangedByName'>): string | null {
  const when = rfq.statusChangedAt === null ? '' : ` on ${instant(rfq.statusChangedAt)}`;
  const who = rfq.statusChangedByName;

  switch (rfq.status) {
    case 'submitted':
      return `Waiting for approval by ${rfq.approverRoleName ?? 'the role that approves RFQs'}.${who === null ? '' : ` Submitted by ${who}${when}.`}`;
    case 'returned':
      return `Returned by ${who ?? 'an approver'}${when}${rfq.returnReason === null ? '.' : `: ${rfq.returnReason}`}`;
    case 'approved':
      return `Approved by ${who ?? 'an approver'}${when}.`;
    default:
      return null;
  }
}

/** The ways an action on an RFQ is refused that the window says in words of its own. */
const REFUSALS: Readonly<Record<string, string>> = {
  'rfq.no_approver': 'No role has been chosen to approve RFQs. Ask an administrator to choose one in Operations, RFQ Settings.',
  'rfq.not_an_approver': 'Only people in the role that approves RFQs can approve or return this RFQ.',
};

/** The codes that say somebody else got there first: what the window shows is out of date, and is read again. */
export const OUT_OF_DATE: readonly string[] = ['conflict.stale_record', 'rfq.not_waiting_for_approval', 'rfq.not_changeable'];

/**
 * What a refusal says, for a person. `unsaved` says the window holds changes that were not saved, so that a stale version is told as what it
 * means to them: their changes did not go in.
 */
export function refusalWords(failure: ApiError, unsaved = false): string {
  if (failure.code === 'conflict.stale_record') {
    return unsaved
      ? 'Somebody else changed this RFQ while you had it open, so your changes were not saved. Close it and open it again to see what it says now.'
      : 'Somebody else changed this RFQ after you opened it. It is shown as it is now.';
  }

  return REFUSALS[failure.code] ?? failure.message;
}
