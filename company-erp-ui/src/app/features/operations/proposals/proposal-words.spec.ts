import { ApiError } from '@erp/core';
import { proposalDetail } from '../../../../testing/proposal';
import { isOutOfDate, outcomeNote, proposalRefusal, wasTried } from './proposal-words';

const failure = (code: string, message = 'The words of the server.') => new ApiError(409, code, message);

describe('proposal words', () => {
  it('say a refusal in the words of the server, and what a stale row means', () => {
    expect(proposalRefusal(failure('proposal.closed'))).toBe('The words of the server.');
    expect(proposalRefusal(failure('conflict.stale_record'))).toContain('It is shown as it is now.');
    expect(proposalRefusal(failure('conflict.stale_record'), true)).toContain('your changes were not saved');
  });

  it('know when the window is out of date, and when the mail service was asked', () => {
    expect(['proposal.closed', 'proposal.already_sent', 'conflict.stale_record'].map((code) => isOutOfDate(failure(code)))).toEqual([true, true, true]);
    expect(isOutOfDate(failure('proposal.prices_changed'))).toBe(false);
    expect([wasTried(failure('mail.delivery_failed')), wasTried(failure('proposal.not_ready'))]).toEqual([true, false]);
  });

  it('tell how it ended', () => {
    const decided = { decidedAt: '2026-12-28T10:00:00+00:00', decidedByName: 'Grace Hopper' };
    expect(outcomeNote(proposalDetail())).toBeNull();
    expect(outcomeNote(proposalDetail({ status: 'finalised', customerOrderNumber: '45', customerOrderDate: '2026-12-27', ...decided }))).toEqual({
      tone: 'success',
      words: expect.stringMatching(/^Finalised on 28 Dec 2026.* by Grace Hopper\. The customer's order: 45 of 27 Dec 2026\. The price comparison/) as string,
    });
    expect(outcomeNote(proposalDetail({ status: 'finalised' }))?.words).not.toContain('order');
    expect(outcomeNote(proposalDetail({ status: 'not_accepted', notAcceptedReason: 'Too late', ...decided }))?.words).toContain('by Grace Hopper: Too late. The price');
    expect(outcomeNote(proposalDetail({ status: 'sent', reopenReason: 'By mistake!' }))).toEqual({ tone: 'info', words: 'Reopened: By mistake!' });
  });
});
