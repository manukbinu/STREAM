import { ApiError } from '@erp/core';
import { approvedCostSheet, costSheetDetail, returnedCostSheet, submittedCostSheet } from '../../../../testing/cost-sheet';
import { approvalNote, costSheetRefusal, isOutOfDate } from './cost-sheet-words';

describe('what a refusal says', () => {
  it('is the server\'s own words, which are made to be acted on', () => {
    expect(costSheetRefusal(new ApiError(409, 'cost_sheet.costs_changed', 'A cost has changed. Look at the figures again.'))).toBe('A cost has changed. Look at the figures again.');
  });

  it('is what a stale row means to whoever entered something, and to whoever only looked', () => {
    const stale = new ApiError(409, 'conflict.stale_record', 'The record was changed.');

    expect(costSheetRefusal(stale, true)).toContain('your changes were not saved');
    expect(costSheetRefusal(stale)).toContain('It is shown as it is now.');
  });

  it('means that the cost sheet is another by now for some codes only', () => {
    const outOfDate = (code: string) => isOutOfDate(new ApiError(409, code, ''));

    expect(['cost_sheet.not_changeable', 'cost_sheet.not_waiting_for_approval', 'cost_sheet.not_submitted', 'conflict.stale_record'].every(outOfDate)).toBe(true);
    expect(['cost_sheet.costs_changed', 'cost_sheet.not_an_approver', 'internal_error'].some(outOfDate)).toBe(false);
  });
});

describe('where a cost sheet stands in the approval', () => {
  it('is nothing for a draft: nobody is asked about it', () => {
    expect(approvalNote(costSheetDetail())).toBeNull();
  });

  it('is who it is waiting for, and who submitted it when', () => {
    const note = approvalNote(submittedCostSheet());

    expect(note?.tone).toBe('info');
    expect(note?.words).toMatch(/^Waiting for approval by Sales managers\. Submitted by Ada Lovelace on 23 Dec 2026, \d\d:\d\d\.$/);
  });

  it('is who sent it back, when and why', () => {
    const note = approvalNote(returnedCostSheet());

    expect(note?.tone).toBe('warning');
    expect(note?.words).toMatch(/^Returned by Grace Hopper on 23 Dec 2026, \d\d:\d\d: Ask Sample Trading for a better price first\.$/);
  });

  it('is who approved it when', () => {
    const note = approvalNote(approvedCostSheet());

    expect(note?.tone).toBe('success');
    expect(note?.words).toMatch(/^Approved by Grace Hopper on 23 Dec 2026, \d\d:\d\d\.$/);
  });

  it('is said without a name or a time that is not known', () => {
    const nobody = { statusChangedAt: null, statusChangedByName: null, approverRoleName: null, returnReason: null };

    expect(approvalNote(submittedCostSheet(nobody))?.words).toBe('Waiting for approval by the role that approves cost sheets.');
    expect(approvalNote(returnedCostSheet(nobody))?.words).toBe('Returned by an approver.');
    expect(approvalNote(approvedCostSheet(nobody))?.words).toBe('Approved by an approver.');
  });
});
