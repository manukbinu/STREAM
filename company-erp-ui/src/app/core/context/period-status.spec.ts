import { PERIOD_STATUSES, periodStatusPresentation, readPeriodStatus } from './period-status';

describe('how a year or period says where it stands', () => {
  it('has the four statuses of the life cycle, in the order it goes through them', () => {
    expect(PERIOD_STATUSES).toEqual(['draft', 'open', 'closed', 'locked']);
  });

  it.each([
    ['draft', 'Draft', 'neutral', 'pencil'],
    ['open', 'Open', 'success', 'unlock'],
    ['closed', 'Closed', 'warning', 'circle-check'],
    ['locked', 'Locked', 'danger', 'lock'],
  ] as const)('%s is the word %s, in the %s tone, with the drawing %s', (status, label, tone, icon) => {
    expect(periodStatusPresentation(status)).toEqual({ label, tone, icon });
  });

  it('is never colour alone: every status has words and a drawing of its own', () => {
    const presentations = PERIOD_STATUSES.map(periodStatusPresentation);

    expect(new Set(presentations.map((presentation) => presentation.label)).size).toBe(4);
    expect(new Set(presentations.map((presentation) => presentation.icon)).size).toBe(4);
    expect(new Set(presentations.map((presentation) => presentation.tone)).size).toBe(4);
  });

  describe('reading a status', () => {
    it.each([
      ['Draft', 'draft'],
      ['Open', 'open'],
      ['Closed', 'closed'],
      ['Locked', 'locked'],
      ['open', 'open'],
      ['LOCKED', 'locked'],
    ] as const)('"%s" is %s, whichever way it is spelt', (written, status) => {
      expect(readPeriodStatus(written)).toBe(status);
    });

    it.each([undefined, null, '', 'Archived', 42, {}])('%j is read as closed, the cautious reading: nothing is posted in it', (written) => {
      expect(readPeriodStatus(written)).toBe('closed');
    });
  });
});
