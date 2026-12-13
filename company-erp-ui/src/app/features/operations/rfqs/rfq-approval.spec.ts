import { ApiError } from '@erp/core';
import { approvalNote, instant, refusalWords } from './rfq-approval';

const standing = (overrides: Partial<Parameters<typeof approvalNote>[0]> = {}) =>
  approvalNote({ status: 'draft', approverRoleName: null, returnReason: null, statusChangedAt: null, statusChangedByName: null, ...overrides });

describe('approvalNote', () => {
  it('says nothing of a draft that was never submitted, nor of one that has gone to the suppliers', () => {
    expect(standing()).toBeNull();
    expect(standing({ status: 'sent', approverRoleName: 'Buyers', statusChangedByName: 'Aisha Khan', statusChangedAt: '2026-12-12T09:30:00Z' })).toBeNull();
  });

  it('says who an RFQ that is waiting is waiting for, and who submitted it and when', () => {
    const note = standing({ status: 'submitted', approverRoleName: 'Buyers', statusChangedByName: 'Aisha Khan', statusChangedAt: '2026-12-12T09:30:00Z' });

    expect(note).toContain('Waiting for approval by Buyers.');
    expect(note).toContain('Submitted by Aisha Khan on 12 December 2026');
  });

  it('says what it can when it is not told who submitted it, or when', () => {
    expect(standing({ status: 'submitted', approverRoleName: 'Buyers' })).toBe('Waiting for approval by Buyers.');
    expect(standing({ status: 'submitted' })).toBe('Waiting for approval by the role that approves RFQs.');
  });

  it('says who sent an RFQ back, when, and why', () => {
    const note = standing({ status: 'returned', statusChangedByName: 'Omar Said', statusChangedAt: '2026-12-12T09:30:00Z', returnReason: 'The quantity of line 2 is wrong.' });

    expect(note).toMatch(/^Returned by Omar Said on 12 December 2026, \d\d:\d\d: The quantity of line 2 is wrong\.$/);
  });

  it('says an RFQ was returned when it does not say why', () => {
    expect(standing({ status: 'returned', statusChangedByName: 'Omar Said' })).toBe('Returned by Omar Said.');
  });

  it('says who approved an RFQ, and when', () => {
    expect(standing({ status: 'approved', statusChangedByName: 'Omar Said', statusChangedAt: '2026-12-12T09:30:00Z' })).toMatch(/^Approved by Omar Said on 12 December 2026, \d\d:\d\d\.$/);
    expect(standing({ status: 'approved' })).toBe('Approved by an approver.');
  });
});

describe('instant', () => {
  it('writes a moment in the person\'s own time, and gives back what it cannot read', () => {
    expect(instant('2026-12-12T09:30:00Z')).toMatch(/^12 December 2026, \d\d:\d\d$/);
    expect(instant('not a time')).toBe('not a time');
  });
});

describe('refusalWords', () => {
  const refusal = (code: string, message = 'The server says no.') => new ApiError(409, code, message);

  it('says in its own words that nobody has been chosen to approve, and where to choose', () => {
    expect(refusalWords(refusal('rfq.no_approver'))).toBe('No role has been chosen to approve RFQs. Ask an administrator to choose one in Operations, RFQ Settings.');
  });

  it('says in its own words that only the people in the role approve', () => {
    expect(refusalWords(refusal('rfq.not_an_approver'))).toBe('Only people in the role that approves RFQs can approve or return this RFQ.');
  });

  it('says somebody else changed it, as what it means: the RFQ is shown as it is now, or the changes were not saved', () => {
    expect(refusalWords(refusal('conflict.stale_record'))).toBe('Somebody else changed this RFQ after you opened it. It is shown as it is now.');
    expect(refusalWords(refusal('conflict.stale_record'), true)).toContain('your changes were not saved');
  });

  it('says what the server said when it has nothing better', () => {
    expect(refusalWords(refusal('rfq.not_waiting_for_approval', 'This RFQ is not waiting for approval.'))).toBe('This RFQ is not waiting for approval.');
  });
});
