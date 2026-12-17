import { RFQ_STAGES, allRfqs, count, inProgress, leading, leftOut, shortDay, stageOf, things, type DashboardRfqs } from './dashboard-models';

const RFQS: DashboardRfqs = { draft: 3, submitted: 1, returned: 2, approved: 4, sent: 5, awaitingMyApproval: 1, latest: [] };

describe('the dashboard’s sums', () => {
  it('names the stages of an RFQ in the order it goes through them', () => {
    expect(RFQ_STAGES.map((stage) => stage.stage)).toEqual(['draft', 'submitted', 'returned', 'approved', 'sent']);
    expect(RFQ_STAGES.map((stage) => stage.label)).toEqual(['Draft', 'Waiting for approval', 'Returned', 'Approved', 'Sent to suppliers']);
  });

  it('shows a stage it does not know as the server wrote it, not as nothing', () => {
    expect(stageOf('approved')).toEqual({ stage: 'approved', label: 'Approved', tone: 'success' });
    expect(stageOf('quoted')).toEqual({ label: 'Quoted', tone: 'neutral' });
  });

  it('counts as in progress everything that has not gone to the suppliers yet', () => {
    expect(inProgress(RFQS)).toBe(10);
    expect(allRfqs(RFQS)).toBe(15);
  });

  it('writes numbers as they are read, and things in the singular when there is one', () => {
    expect(count(8063)).toBe('8,063');
    expect(things(1, 'item', 'items')).toBe('1 item');
    expect(things(1331, 'item', 'items')).toBe('1,331 items');
    expect(things(0, 'item', 'items')).toBe('0 items');
  });

  it('writes a day as it is read under a graph, whatever the time zone of the person who reads it', () => {
    expect(shortDay('2026-12-04')).toBe('4 Dec');
    expect(shortDay('2027-01-31')).toBe('31 Jan');
    expect(shortDay('not a day')).toBe('not a day');
  });

  it('keeps the first rows of a list that is in order, and adds up the rest', () => {
    const rows = [5, 4, 3, 2, 1];

    expect(leading(rows, 3, (row) => row)).toEqual({ shown: [5, 4, 3], more: 2, moreTotal: 3 });
    expect(leading(rows, 8, (row) => row)).toEqual({ shown: rows, more: 0, moreTotal: 0 });
  });

  it('says what a list of bars leaves out, and nothing when it leaves nothing out', () => {
    const words = {
      row: ['country', 'countries'] as const,
      thing: ['supplier', 'suppliers'] as const,
      unplaced: (unplaced: string, number: number) => `${unplaced} ${number === 1 ? 'has' : 'have'} no country set.`,
    };

    expect(leftOut({ more: 0, moreTotal: 0 }, 0, words)).toBeUndefined();
    expect(leftOut({ more: 65, moreTotal: 1443 }, 0, words)).toBe('And 65 more countries with 1,443 suppliers.');
    expect(leftOut({ more: 1, moreTotal: 1 }, 1, words)).toBe('And 1 more country with 1 supplier. 1 supplier has no country set.');
    expect(leftOut({ more: 0, moreTotal: 0 }, 2383, words)).toBe('2,383 suppliers have no country set.');
  });
});
